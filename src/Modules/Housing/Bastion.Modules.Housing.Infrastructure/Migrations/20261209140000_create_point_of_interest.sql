-- migrate:up
-- Points of interest from OpenStreetMap (ODbL: shown with "© OpenStreetMap contributors", never published), replaced
-- as a whole by every import; when and how many were imported is in the run history of the ImportPointsOfInterest job
-- (job_run). osm_element: "node/123", "way/456" or "relation/789". geom: the point, or the area (a park, a forest, a
-- supermarket's building) simplified to about 10 m, in the Polish national grid PUWG 1992 (EPSG:2180), whose units are
-- metres: distances need no conversion and are measured to an area's edge (0 inside it).
CREATE TABLE housing.point_of_interest (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    category integer NOT NULL,
    name text,
    osm_element text NOT NULL,
    geom geometry(Geometry, 2180) NOT NULL
);

-- "The nearest of this category": one GiST index over the category and the geometry (btree_gist), so a query ordered by
-- distance (geom <-> point) walks only that category's part of the index.
CREATE INDEX ON housing.point_of_interest USING gist (category, geom);

-- The nearest point of interest of each category to an offer's point (straight line), written for new and moved listed
-- offers at the end of every collecting run and for all after every import; latitude and longitude: the nearest point
-- of it (on an area's edge, or the offer's own point inside the area). A category with none within the search radius
-- has no row.
CREATE TABLE housing.offer_point_of_interest (
    offer_id integer NOT NULL REFERENCES housing.offer (id) ON DELETE CASCADE,
    category integer NOT NULL,
    point_of_interest_id integer NOT NULL REFERENCES housing.point_of_interest (id) ON DELETE CASCADE,
    distance_m integer NOT NULL,
    latitude double precision NOT NULL,
    longitude double precision NOT NULL,
    PRIMARY KEY (offer_id, category)
);

CREATE INDEX ON housing.offer_point_of_interest (point_of_interest_id);

-- migrate:down
DROP TABLE housing.offer_point_of_interest;
DROP TABLE housing.point_of_interest;
