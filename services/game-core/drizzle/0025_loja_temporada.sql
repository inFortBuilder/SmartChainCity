CREATE TABLE "game"."season_item" (
	"account_id" uuid NOT NULL,
	"season" text NOT NULL,
	"item" text NOT NULL,
	"created_at" timestamp with time zone NOT NULL
);
--> statement-breakpoint
CREATE UNIQUE INDEX "season_item_unique" ON "game"."season_item" USING btree ("account_id","season","item");