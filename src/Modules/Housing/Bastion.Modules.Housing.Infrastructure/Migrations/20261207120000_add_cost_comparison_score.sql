-- migrate:up
-- score: the offer's place among all compared offers by expected / own monthly cost, 0 to 100 (50 typical, more is better
-- value); typical_total is now the expected cost from the pricing model. The rows are written again by the next run.
DELETE FROM housing.cost_comparison;
ALTER TABLE housing.cost_comparison ADD COLUMN score integer NOT NULL;
DROP INDEX housing.cost_comparison_difference_percent_idx;
CREATE INDEX ON housing.cost_comparison (score);

-- migrate:down
DROP INDEX housing.cost_comparison_score_idx;
CREATE INDEX ON housing.cost_comparison (difference_percent);
ALTER TABLE housing.cost_comparison DROP COLUMN score;
