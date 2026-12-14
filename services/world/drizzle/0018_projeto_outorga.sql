ALTER TABLE "world"."lot_project" DROP CONSTRAINT "lot_project_status_check";--> statement-breakpoint
ALTER TABLE "world"."lot_project" ADD COLUMN "outorga_m2" numeric(12, 2) DEFAULT '0' NOT NULL;--> statement-breakpoint
ALTER TABLE "world"."lot_project" ADD COLUMN "outorga_centi_scity" numeric(20, 0) DEFAULT '0' NOT NULL;--> statement-breakpoint
ALTER TABLE "world"."lot_project" ADD COLUMN "outorga_paid_at" timestamp with time zone;--> statement-breakpoint
ALTER TABLE "world"."lot_project" ADD CONSTRAINT "lot_project_status_check" CHECK ("world"."lot_project"."status" in ('draft', 'pending', 'active', 'superseded', 'failed'));