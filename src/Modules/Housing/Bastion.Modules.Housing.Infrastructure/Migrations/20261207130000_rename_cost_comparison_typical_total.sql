-- migrate:up
-- The pricing model's expected monthly cost, not a typical value of the comparables any more.
ALTER TABLE housing.cost_comparison RENAME COLUMN typical_total TO expected_total;

-- migrate:down
ALTER TABLE housing.cost_comparison RENAME COLUMN expected_total TO typical_total;
