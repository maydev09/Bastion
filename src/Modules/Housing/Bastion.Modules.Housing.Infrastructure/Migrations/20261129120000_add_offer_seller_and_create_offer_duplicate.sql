-- migrate:up
-- Who lists the offer, from its detail page: the seller's account on the portal (seller_id, as the portal writes it; also
-- of a private person, an opaque number without a name), the kind of seller (OfferSellerType) and the seller's own number
-- of the offer (seller_reference, an agency's system; most private sellers leave it empty). Null until the detail page is
-- read; parsing the stored detail pages again fills them.
ALTER TABLE housing.offer ADD COLUMN seller_id text;
ALTER TABLE housing.offer ADD COLUMN seller_type integer;
ALTER TABLE housing.offer ADD COLUMN seller_reference text;

-- An offer that lists a flat an earlier offer of the same seller already lists: posted twice, or listed again after the
-- earlier one was removed. first_offer_id is the first offer of the flat (it has no row itself); reason is why they were
-- matched (OfferDuplicateReason). Both offers stay; the statistics count the flat once. Recalculated for all offers at the
-- end of every collecting run. calculated_at: when the row got its current values.
CREATE TABLE housing.offer_duplicate (
    offer_id integer PRIMARY KEY REFERENCES housing.offer (id) ON DELETE CASCADE,
    first_offer_id integer NOT NULL REFERENCES housing.offer (id) ON DELETE CASCADE,
    reason integer NOT NULL,
    calculated_at timestamptz NOT NULL
);

CREATE INDEX ON housing.offer_duplicate (first_offer_id);

-- migrate:down
DROP TABLE housing.offer_duplicate;
ALTER TABLE housing.offer DROP COLUMN seller_reference;
ALTER TABLE housing.offer DROP COLUMN seller_type;
ALTER TABLE housing.offer DROP COLUMN seller_id;
