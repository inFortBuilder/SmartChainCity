ALTER TABLE "game"."bus_trip" ADD COLUMN "commute_shift_id" uuid;--> statement-breakpoint
CREATE INDEX "bus_trip_avatar_arrived_idx" ON "game"."bus_trip" USING btree ("avatar_id","arrived_at");