CREATE TABLE "world"."lot_project" (
	"id" uuid PRIMARY KEY NOT NULL,
	"city" text NOT NULL,
	"lot_id" integer NOT NULL,
	"property_id" uuid,
	"account_id" uuid NOT NULL,
	"version" integer NOT NULL,
	"status" text NOT NULL,
	"kit" text NOT NULL,
	"data" jsonb NOT NULL,
	"total_cents" numeric(20, 0) NOT NULL,
	"charged_cents" numeric(20, 0) NOT NULL,
	"height_m" real NOT NULL,
	"gfa_m2" real NOT NULL,
	"triangles" integer NOT NULL,
	"created_at" timestamp with time zone NOT NULL,
	"activated_at" timestamp with time zone,
	CONSTRAINT "lot_project_status_check" CHECK ("world"."lot_project"."status" in ('draft', 'pending', 'active', 'superseded'))
);
--> statement-breakpoint
ALTER TABLE "world"."lot_project" ADD CONSTRAINT "lot_project_property_id_property_id_fk" FOREIGN KEY ("property_id") REFERENCES "world"."property"("id") ON DELETE no action ON UPDATE no action;--> statement-breakpoint
CREATE UNIQUE INDEX "lot_project_draft_idx" ON "world"."lot_project" USING btree ("city","lot_id") WHERE "world"."lot_project"."status" = 'draft';--> statement-breakpoint
CREATE UNIQUE INDEX "lot_project_pending_idx" ON "world"."lot_project" USING btree ("city","lot_id") WHERE "world"."lot_project"."status" = 'pending';--> statement-breakpoint
CREATE UNIQUE INDEX "lot_project_active_idx" ON "world"."lot_project" USING btree ("city","lot_id") WHERE "world"."lot_project"."status" = 'active';--> statement-breakpoint
CREATE UNIQUE INDEX "lot_project_version_idx" ON "world"."lot_project" USING btree ("city","lot_id","version") WHERE "world"."lot_project"."status" <> 'draft';--> statement-breakpoint
CREATE INDEX "lot_project_stale_idx" ON "world"."lot_project" USING btree ("status","created_at");