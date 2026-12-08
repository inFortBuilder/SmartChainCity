CREATE TABLE "game"."bus_trip" (
	"id" uuid PRIMARY KEY NOT NULL,
	"avatar_id" uuid NOT NULL,
	"account_id" uuid NOT NULL,
	"day" text NOT NULL,
	"line" text NOT NULL,
	"from_stop" integer NOT NULL,
	"to_stop" integer NOT NULL,
	"fare_cents" numeric(38, 0) NOT NULL,
	"bonus_cents" numeric(38, 0) NOT NULL,
	"status" text NOT NULL,
	"boarded_at" timestamp with time zone NOT NULL,
	"arrived_at" timestamp with time zone,
	CONSTRAINT "bus_trip_status_check" CHECK ("game"."bus_trip"."status" in ('riding', 'arrived', 'done'))
);
--> statement-breakpoint
CREATE INDEX "bus_trip_account_day_idx" ON "game"."bus_trip" USING btree ("account_id","day");