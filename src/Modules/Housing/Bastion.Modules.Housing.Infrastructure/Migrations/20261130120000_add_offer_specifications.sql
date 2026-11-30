-- migrate:up
-- More of what the detail page says about the flat; null until the detail page is read or when it does not say, and
-- parsing the stored detail pages again fills them. floor_position: where the flat lies when the page gives no floor
-- number (OfferFloorPosition; floor is then null). window_frame (OfferWindowFrame), building_material
-- (OfferBuildingMaterial), energy_certificate (OfferEnergyCertificate), rent_to_students (Answer: whether the seller
-- also rents to students).
ALTER TABLE housing.offer ADD COLUMN floor_position integer;
ALTER TABLE housing.offer ADD COLUMN window_frame integer;
ALTER TABLE housing.offer ADD COLUMN building_material integer;
ALTER TABLE housing.offer ADD COLUMN energy_certificate integer;
ALTER TABLE housing.offer ADD COLUMN rent_to_students integer;

-- migrate:down
ALTER TABLE housing.offer DROP COLUMN rent_to_students;
ALTER TABLE housing.offer DROP COLUMN energy_certificate;
ALTER TABLE housing.offer DROP COLUMN building_material;
ALTER TABLE housing.offer DROP COLUMN window_frame;
ALTER TABLE housing.offer DROP COLUMN floor_position;
