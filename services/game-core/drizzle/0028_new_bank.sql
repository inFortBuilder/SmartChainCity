CREATE TABLE "game"."bank_account" (
	"account_id" uuid PRIMARY KEY NOT NULL,
	"number" text NOT NULL,
	"opened_at" timestamp with time zone NOT NULL
);
--> statement-breakpoint
CREATE TABLE "game"."bank_investment" (
	"id" uuid PRIMARY KEY NOT NULL,
	"account_id" uuid NOT NULL,
	"plan" text NOT NULL,
	"principal_cents" numeric(38, 0) NOT NULL,
	"rate_bps" integer NOT NULL,
	"status" text NOT NULL,
	"started_at" timestamp with time zone NOT NULL,
	"matures_at" timestamp with time zone NOT NULL,
	"redeemed_at" timestamp with time zone,
	"yield_cents" numeric(38, 0) NOT NULL,
	CONSTRAINT "bank_investment_status_check" CHECK ("game"."bank_investment"."status" in ('pending', 'active', 'redeemed'))
);
--> statement-breakpoint
CREATE TABLE "game"."bank_loan" (
	"id" uuid PRIMARY KEY NOT NULL,
	"account_id" uuid NOT NULL,
	"principal_cents" numeric(38, 0) NOT NULL,
	"rate_bps" integer NOT NULL,
	"interest_cents" numeric(38, 0) NOT NULL,
	"status" text NOT NULL,
	"taken_at" timestamp with time zone NOT NULL,
	"due_at" timestamp with time zone NOT NULL,
	"paid_at" timestamp with time zone,
	"paid_cents" numeric(38, 0) NOT NULL,
	CONSTRAINT "bank_loan_status_check" CHECK ("game"."bank_loan"."status" in ('pending', 'open', 'paid'))
);
--> statement-breakpoint
CREATE INDEX "bank_investment_account_idx" ON "game"."bank_investment" USING btree ("account_id","started_at");--> statement-breakpoint
CREATE INDEX "bank_loan_account_idx" ON "game"."bank_loan" USING btree ("account_id","taken_at");--> statement-breakpoint
CREATE UNIQUE INDEX "bank_loan_one_open_idx" ON "game"."bank_loan" USING btree ("account_id") WHERE status in ('pending', 'open');