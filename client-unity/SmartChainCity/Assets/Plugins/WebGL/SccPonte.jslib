// Ponte do Unity (build Web) com o navegador: o WebSocket do chat do bairro (o .NET não tem socket no WebGL), o login
// com a carteira e as ações do Mercado, assinadas pela carteira do navegador. A carteira é a mesma do mapa web: o módulo carteira.js
// (MetaMask ou, na máquina local, a carteira de teste no anvil), importado do mesmo servidor. As respostas voltam ao
// objeto "SccPonte" (PonteWebGL.cs) pelo SendMessage.
var SccPonte = {
  $scc: {
    sockets: {},
    proximo: 1,
    responder: function (metodo, texto) {
      SendMessage('SccPonte', metodo, texto);
    },
    base64: function (bytes) {
      var s = '';
      for (var i = 0; i < bytes.length; i += 0x8000) s += String.fromCharCode.apply(null, bytes.subarray(i, i + 0x8000));
      return btoa(s);
    },
  },

  // O fuso do navegador (minutos a somar ao UTC), para o relógio do celular mostrar a hora de onde o jogador está.
  SccFusoMinutos: function () {
    return -new Date().getTimezoneOffset();
  },

  SccSocketAbrir__deps: ['$scc'],
  SccSocketAbrir: function (url) {
    var id = scc.proximo++;
    var ws = new WebSocket(UTF8ToString(url));
    ws.binaryType = 'arraybuffer';
    ws.onopen = function () { scc.responder('Socket', id + '|abriu'); };
    ws.onmessage = function (e) {
      if (typeof e.data === 'string') return;
      scc.responder('Socket', id + '|dados|' + scc.base64(new Uint8Array(e.data)));
    };
    ws.onclose = function (e) {
      scc.responder('Socket', id + '|fechou|' + (e.reason || e.code));
      delete scc.sockets[id];
    };
    scc.sockets[id] = ws;
    return id;
  },

  SccSocketEnviar__deps: ['$scc'],
  SccSocketEnviar: function (id, ptr, tamanho) {
    var ws = scc.sockets[id];
    if (ws && ws.readyState === 1) ws.send(HEAPU8.slice(ptr, ptr + tamanho));
  },

  SccSocketFechar__deps: ['$scc'],
  SccSocketFechar: function (id) {
    var ws = scc.sockets[id];
    if (ws) ws.close();
    delete scc.sockets[id];
  },

  // A carteira de teste do mapa web (servidor.js): a mesma chave guardada no navegador ("scc-carteira-de-teste"), então
  // o Unity e o mapa web entram com a mesma conta. Assina a mensagem SIWE com o nonce do gateway e responde ao objeto
  // "SccPonte" com "ok|{json}" (endereço, mensagem e assinatura) ou "erro|mensagem". Só na máquina local.
  SccCarteiraTeste__deps: ['$scc'],
  SccCarteiraTeste: function (noncePtr, frasePtr) {
    var nonce = UTF8ToString(noncePtr);
    var frase = UTF8ToString(frasePtr);
    var VIEM = 'https://esm.sh/viem@2.21.54';
    var CHAVE = 'scc-carteira-de-teste';
    var importar = new Function('u', 'return import(u)');
    var falhou = function (e) { scc.responder('Carteira', 'erro|' + String((e && (e.shortMessage || e.message)) || e).split('\n')[0].slice(0, 200)); };
    if (['localhost', '127.0.0.1'].indexOf(location.hostname) < 0) return falhou(new Error('A carteira de teste só existe na máquina local.'));
    Promise.all([importar(VIEM + '/accounts'), importar(VIEM + '/siwe')]).then(function (m) {
      var chave = null;
      try { chave = localStorage.getItem(CHAVE); } catch (e) {}
      if (!chave || typeof chave !== 'string') {
        chave = m[0].generatePrivateKey();
        try { localStorage.setItem(CHAVE, chave); } catch (e) {} // crua, como o storage do servidor.js
      }
      var conta = m[0].privateKeyToAccount(chave);
      var mensagem = m[1].createSiweMessage({ address: conta.address, chainId: 97, domain: location.host, nonce: nonce, uri: location.origin, version: '1', statement: frase });
      return conta.signMessage({ message: mensagem }).then(function (assinatura) {
        scc.responder('Carteira', 'ok|' + JSON.stringify({ address: conta.address, message: mensagem, signature: assinatura }));
      });
    }).catch(falhou);
  },

  // A MetaMask da página (o siweProof do servidor.js): pede a conta, monta a mensagem SIWE com o nonce do gateway e
  // pede a assinatura (personal_sign). Responde ao "SccPonte" como a carteira de teste: "ok|{json}" ou "erro|mensagem".
  SccCarteiraMetaMask__deps: ['$scc'],
  SccCarteiraMetaMask: function (noncePtr, frasePtr) {
    var nonce = UTF8ToString(noncePtr);
    var frase = UTF8ToString(frasePtr);
    var VIEM = 'https://esm.sh/viem@2.21.54';
    var importar = new Function('u', 'return import(u)');
    var falhou = function (e) {
      var m = String((e && (e.shortMessage || e.message)) || e);
      if (/User rejected|denied/i.test(m)) m = 'Você recusou na carteira.';
      scc.responder('Carteira', 'erro|' + m.split('\n')[0].slice(0, 200));
    };
    if (!window.ethereum) return falhou(new Error('Instale a MetaMask neste navegador para entrar com a carteira.'));
    var endereco;
    window.ethereum.request({ method: 'eth_requestAccounts' })
      .then(function (contas) { return Promise.all([importar(VIEM), importar(VIEM + '/siwe')]).then(function (m) { return [contas, m]; }); })
      .then(function (x) {
        endereco = x[1][0].getAddress(x[0][0]);
        var mensagem = x[1][1].createSiweMessage({ address: endereco, chainId: 97, domain: location.host, nonce: nonce, uri: location.origin, version: '1', statement: frase });
        return window.ethereum.request({ method: 'personal_sign', params: [mensagem, endereco] }).then(function (assinatura) {
          scc.responder('Carteira', 'ok|' + JSON.stringify({ address: endereco, message: mensagem, signature: assinatura }));
        });
      })
      .catch(falhou);
  },

  // As ações do Mercado (comprar, cancelar a venda, lance, encerrar e cancelar o leilão), pelo mercado-acoes.js do site:
  // as mesmas regras do mercado.js. Responde como o lance ("Lance": "ok|mensagem" ou "erro|mensagem").
  SccMercado__deps: ['$scc'],
  SccMercado: function (acaoPtr, mercadoPtr, idPtr, valorPtr, precoPtr) {
    var acao = UTF8ToString(acaoPtr);
    var dados = { mercado: UTF8ToString(mercadoPtr), id: UTF8ToString(idPtr), valor: UTF8ToString(valorPtr), preco: UTF8ToString(precoPtr) };
    var importar = new Function('u', 'return import(u)');
    var params = new URLSearchParams(location.search);
    var modulo = params.get('mercado-acoes') || new URL('../../../docs/proposta-cidade-realista/mercado-acoes.js', location.href).href;
    importar(modulo).then(function (m) {
      return m.executar(acao, dados).then(
        function (feito) { scc.responder('Lance', 'ok|' + feito); },
        function (e) { scc.responder('Lance', 'erro|' + m.erro(e)); });
    }).catch(function (e) {
      scc.responder('Lance', 'erro|' + String((e && e.message) || e).split('\n')[0].slice(0, 200));
    });
  },
};

autoAddDeps(SccPonte, '$scc');
mergeInto(LibraryManager.library, SccPonte);
