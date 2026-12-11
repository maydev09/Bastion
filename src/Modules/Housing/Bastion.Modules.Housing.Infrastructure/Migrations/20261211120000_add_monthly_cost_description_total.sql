-- migrate:up
-- The monthly total the description states ("łącznie 2 766 zł"), in the currency of the cost, with the words it came from.
-- Shown next to total, never part of it. The next recalculation of the costs fills it for the listed offers; a removed
-- offer keeps the cost of its time, without one.
ALTER TABLE housing.monthly_cost
    ADD COLUMN description_total numeric(14,2),
    ADD COLUMN description_total_quote text;

-- migrate:down
ALTER TABLE housing.monthly_cost
    DROP COLUMN description_total,
    DROP COLUMN description_total_quote;
