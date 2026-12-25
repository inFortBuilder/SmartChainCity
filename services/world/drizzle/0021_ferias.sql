CREATE TABLE "world"."vacation_house" (
	"id" uuid PRIMARY KEY NOT NULL,
	"city" text NOT NULL,
	"number" integer NOT NULL,
	"owner_account_id" uuid NOT NULL,
	"price_cents" numeric(20, 0) NOT NULL,
	"status" text NOT NULL,
	"cents_per_day" numeric(20, 0),
	"created_at" timestamp with time zone NOT NULL,
	CONSTRAINT "vacation_house_status_check" CHECK ("world"."vacation_house"."status" in ('pending', 'owned'))
);
--> statement-breakpoint
CREATE TABLE "world"."vacation_lease" (
	"id" uuid PRIMARY KEY NOT NULL,
	"city" text NOT NULL,
	"number" integer NOT NULL,
	"owner_account_id" uuid,
	"tenant_account_id" uuid NOT NULL,
	"avatar_id" uuid NOT NULL,
	"cents_per_day" numeric(20, 0) NOT NULL,
	"days" integer NOT NULL,
	"starts_at" timestamp with time zone NOT NULL,
	"ends_at" timestamp with time zone NOT NULL,
	"status" text NOT NULL,
	"created_at" timestamp with time zone NOT NULL,
	CONSTRAINT "vacation_lease_status_check" CHECK ("world"."vacation_lease"."status" in ('pending', 'paid', 'failed'))
);
--> statement-breakpoint
CREATE UNIQUE INDEX "vacation_house_number_idx" ON "world"."vacation_house" USING btree ("city","number");--> statement-breakpoint
CREATE INDEX "vacation_house_owner_idx" ON "world"."vacation_house" USING btree ("owner_account_id");--> statement-breakpoint
CREATE INDEX "vacation_house_pending_idx" ON "world"."vacation_house" USING btree ("status","created_at");--> statement-breakpoint
CREATE INDEX "vacation_lease_house_idx" ON "world"."vacation_lease" USING btree ("city","number","ends_at");--> statement-breakpoint
CREATE INDEX "vacation_lease_tenant_idx" ON "world"."vacation_lease" USING btree ("tenant_account_id","ends_at");--> statement-breakpoint
CREATE INDEX "vacation_lease_owner_idx" ON "world"."vacation_lease" USING btree ("owner_account_id");--> statement-breakpoint
CREATE INDEX "vacation_lease_pending_idx" ON "world"."vacation_lease" USING btree ("status","created_at");