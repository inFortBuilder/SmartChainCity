CREATE TABLE "world"."building_report" (
	"id" uuid PRIMARY KEY NOT NULL,
	"building_id" uuid NOT NULL,
	"reporter_account_id" uuid NOT NULL,
	"reason" text NOT NULL,
	"details" text,
	"status" text NOT NULL,
	"note" text,
	"created_at" timestamp with time zone NOT NULL,
	"resolved_at" timestamp with time zone,
	CONSTRAINT "building_report_reason_check" CHECK ("world"."building_report"."reason" in ('offensive', 'trademark', 'copied', 'other')),
	CONSTRAINT "building_report_status_check" CHECK ("world"."building_report"."status" in ('open', 'dismissed', 'upheld'))
);
--> statement-breakpoint
ALTER TABLE "world"."building" ADD COLUMN "model_hidden_at" timestamp with time zone;--> statement-breakpoint
ALTER TABLE "world"."building" ADD COLUMN "model_hidden_note" text;--> statement-breakpoint
ALTER TABLE "world"."building_report" ADD CONSTRAINT "building_report_building_id_building_id_fk" FOREIGN KEY ("building_id") REFERENCES "world"."building"("id") ON DELETE no action ON UPDATE no action;--> statement-breakpoint
CREATE UNIQUE INDEX "building_report_once_idx" ON "world"."building_report" USING btree ("building_id","reporter_account_id");--> statement-breakpoint
CREATE INDEX "building_report_open_idx" ON "world"."building_report" USING btree ("created_at") WHERE "world"."building_report"."status" = 'open';--> statement-breakpoint
CREATE INDEX "building_report_account_idx" ON "world"."building_report" USING btree ("reporter_account_id","created_at");