CREATE TABLE "world"."unit_bill" (
	"id" uuid PRIMARY KEY NOT NULL,
	"unit_id" uuid NOT NULL,
	"building_id" uuid NOT NULL,
	"city" text NOT NULL,
	"lot_id" integer NOT NULL,
	"account_id" uuid NOT NULL,
	"kind" text NOT NULL,
	"period" integer NOT NULL,
	"amount_cents" numeric(20, 0) NOT NULL,
	"fine_cents" numeric(20, 0) NOT NULL,
	"due_at" timestamp with time zone NOT NULL,
	"status" text NOT NULL,
	"paid_at" timestamp with time zone,
	"created_at" timestamp with time zone NOT NULL,
	CONSTRAINT "unit_bill_kind_check" CHECK ("world"."unit_bill"."kind" in ('iptu', 'condominio')),
	CONSTRAINT "unit_bill_status_check" CHECK ("world"."unit_bill"."status" in ('pending', 'paid'))
);
--> statement-breakpoint
ALTER TABLE "world"."unit_bill" ADD CONSTRAINT "unit_bill_unit_id_building_unit_id_fk" FOREIGN KEY ("unit_id") REFERENCES "world"."building_unit"("id") ON DELETE no action ON UPDATE no action;--> statement-breakpoint
CREATE UNIQUE INDEX "unit_bill_period_idx" ON "world"."unit_bill" USING btree ("unit_id","kind","period");--> statement-breakpoint
CREATE INDEX "unit_bill_account_idx" ON "world"."unit_bill" USING btree ("account_id","due_at");--> statement-breakpoint
CREATE INDEX "unit_bill_pending_idx" ON "world"."unit_bill" USING btree ("status","due_at");