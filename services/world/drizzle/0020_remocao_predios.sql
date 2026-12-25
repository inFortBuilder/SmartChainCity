CREATE TABLE "world"."building_refund" (
	"id" uuid PRIMARY KEY NOT NULL,
	"building_id" uuid NOT NULL,
	"kind" text NOT NULL,
	"ref_id" uuid NOT NULL,
	"unit_id" uuid,
	"payee_account_id" uuid NOT NULL,
	"builder_account_id" uuid NOT NULL,
	"currency" text NOT NULL,
	"amount" numeric(78, 0) NOT NULL,
	"from_builder" numeric(78, 0) NOT NULL,
	"status" text NOT NULL,
	"created_at" timestamp with time zone NOT NULL,
	"tried_at" timestamp with time zone,
	"paid_at" timestamp with time zone,
	CONSTRAINT "building_refund_kind_check" CHECK ("world"."building_refund"."kind" in ('outorga', 'unit', 'lease')),
	CONSTRAINT "building_refund_status_check" CHECK ("world"."building_refund"."status" in ('pending', 'paid')),
	CONSTRAINT "building_refund_amount_check" CHECK ("world"."building_refund"."amount" > 0 and "world"."building_refund"."from_builder" >= 0 and "world"."building_refund"."from_builder" <= "world"."building_refund"."amount")
);
--> statement-breakpoint
ALTER TABLE "world"."building" DROP CONSTRAINT "building_status_check";--> statement-breakpoint
DROP INDEX "world"."building_lot_active_idx";--> statement-breakpoint
ALTER TABLE "world"."building_refund" ADD CONSTRAINT "building_refund_building_id_building_id_fk" FOREIGN KEY ("building_id") REFERENCES "world"."building"("id") ON DELETE no action ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "world"."building_refund" ADD CONSTRAINT "building_refund_unit_id_building_unit_id_fk" FOREIGN KEY ("unit_id") REFERENCES "world"."building_unit"("id") ON DELETE no action ON UPDATE no action;--> statement-breakpoint
CREATE UNIQUE INDEX "building_refund_once_idx" ON "world"."building_refund" USING btree ("kind","ref_id");--> statement-breakpoint
CREATE INDEX "building_refund_building_idx" ON "world"."building_refund" USING btree ("building_id");--> statement-breakpoint
CREATE INDEX "building_refund_payee_idx" ON "world"."building_refund" USING btree ("payee_account_id","created_at");--> statement-breakpoint
CREATE INDEX "building_refund_pending_idx" ON "world"."building_refund" USING btree ("tried_at") WHERE "world"."building_refund"."status" = 'pending';--> statement-breakpoint
CREATE UNIQUE INDEX "building_lot_active_idx" ON "world"."building" USING btree ("city","lot_id") WHERE status not in ('rejected', 'removed');--> statement-breakpoint
ALTER TABLE "world"."building" ADD CONSTRAINT "building_status_check" CHECK ("world"."building"."status" in ('pending_payment', 'pending_review', 'approved', 'rejected', 'removed'));