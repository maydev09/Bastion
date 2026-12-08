-- migrate:up
-- certainty (MonthlyCostCertainty): 1 complete, 2 estimated, 3 incomplete (a rent of 0 or below 7 zł/m², which leaves the
-- bills or the admin rent out). The existing rows get it here; every recalculation writes it again.
ALTER TABLE housing.monthly_cost ADD COLUMN certainty integer;
UPDATE housing.monthly_cost c
SET certainty = CASE
    WHEN c.rent_source = 3 THEN 2
    WHEN c.rent = 0 OR c.rent / NULLIF(o.area_m2, 0) < 7 THEN 3
    ELSE 1
END
FROM housing.offer o
WHERE o.id = c.offer_id;
ALTER TABLE housing.monthly_cost ALTER COLUMN certainty SET NOT NULL;

-- migrate:down
ALTER TABLE housing.monthly_cost DROP COLUMN certainty;
