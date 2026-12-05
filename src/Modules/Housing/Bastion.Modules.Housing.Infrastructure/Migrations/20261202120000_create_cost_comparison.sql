-- migrate:up
-- An offer's monthly cost compared with similar offers nearby (the comparables: the same rooms, a similar area), written for
-- every listed offer at the end of every collecting run; a removed offer keeps its last one. typical_total: the comparables'
-- median monthly cost per m² times the offer's area; difference_percent: the offer's monthly cost against it (−14.2 is 14.2%
-- cheaper). comparable_offer_ids: the comparables, the nearest first; an array without foreign keys, as it is read only
-- whole (the offer card, the list of an offer's comparables) and an offer is never deleted, only marked removed.
-- calculated_at: when the row got its current values.
CREATE TABLE housing.cost_comparison (
    offer_id integer PRIMARY KEY REFERENCES housing.offer (id) ON DELETE CASCADE,
    typical_total numeric(14,2) NOT NULL,
    currency integer NOT NULL,
    difference_percent numeric(8,1) NOT NULL,
    comparable_offer_ids integer[] NOT NULL,
    cheaper_comparable_count integer NOT NULL,
    estimated_rent_count integer NOT NULL,
    farthest_km numeric(6,2) NOT NULL,
    calculated_at timestamptz NOT NULL
);

CREATE INDEX ON housing.cost_comparison (difference_percent);

-- migrate:down
DROP TABLE housing.cost_comparison;
