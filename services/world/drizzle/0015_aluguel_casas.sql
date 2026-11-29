CREATE TABLE "world"."house_lease" (
	"id" uuid PRIMARY KEY NOT NULL,
	"property_id" uuid NOT NULL,
	"owner_account_id" uuid NOT NULL,
	"tenant_account_id" uuid NOT NULL,
	"avatar_id" uuid NOT NULL,
	"cents_per_day" numeric(20, 0) NOT NULL,
	"days" integer NOT NULL,
	"starts_at" timestamp with time zone NOT NULL,
	"ends_at" timestamp with time zone NOT NULL,
	"status" text NOT NULL,
	"created_at" timestamp with time zone NOT NULL,
	CONSTRAINT "house_lease_status_check" CHECK ("world"."house_lease"."status" in ('pending', 'paid', 'failed'))
);
--> statement-breakpoint
CREATE TABLE "world"."house_rent_offer" (
	"property_id" uuid PRIMARY KEY NOT NULL,
	"owner_account_id" uuid NOT NULL,
	"city" text NOT NULL,
	"cents_per_day" numeric(20, 0) NOT NULL,
	"updated_at" timestamp with time zone NOT NULL
);
--> statement-breakpoint
ALTER TABLE "world"."house_lease" ADD CONSTRAINT "house_lease_property_id_property_id_fk" FOREIGN KEY ("property_id") REFERENCES "world"."property"("id") ON DELETE no action ON UPDATE no action;--> statement-breakpoint
ALTER TABLE "world"."house_rent_offer" ADD CONSTRAINT "house_rent_offer_property_id_property_id_fk" FOREIGN KEY ("property_id") REFERENCES "world"."property"("id") ON DELETE no action ON UPDATE no action;--> statement-breakpoint
CREATE INDEX "house_lease_property_idx" ON "world"."house_lease" USING btree ("property_id","ends_at");--> statement-breakpoint
CREATE INDEX "house_lease_tenant_idx" ON "world"."house_lease" USING btree ("tenant_account_id","ends_at");--> statement-breakpoint
CREATE INDEX "house_lease_pending_idx" ON "world"."house_lease" USING btree ("status","created_at");--> statement-breakpoint
CREATE INDEX "house_rent_offer_city_idx" ON "world"."house_rent_offer" USING btree ("city","cents_per_day");