# Bastion specification

- **Status:** Draft
- **Last updated:** 2026-11-16

## Problem

- Personal tools tend to be built as separate one-off projects, each with its own
  hosting, database, configuration, UI and conventions. The maintainer already has
  two such legacy projects (a job offers scraper and a flat offers scraper).
- Every new tool repeats the same plumbing work, and there is no single place
  to see and manage everything.

## Vision

Bastion is a personal **headquarters**: one platform that hosts many independent
modules behind one web UI. The platform provides the shared plumbing; each module
brings its own functionality. The two legacy scrapers become the first two modules.
Later modules do not have to be scrapers at all.

## Why it exists

Bastion is for people who are lazy in the good sense: they would rather automate
pointless, repetitive work than do it by hand.

- Today, following flat or job offers means an account on every portal, visiting each one
  regularly and clicking through the same filters. The portals offer little useful automation,
  and every one of them shows the data differently.
- Bastion does that work: it collects offers from many portals into one normalized database
  owned by the user, and recognizes the same offer published on several portals, so the
  user sees it once instead of three times.
- Owning the data is the point. The user has full access to it, can run their own
  analytics on it, and finds what they are looking for faster than on any single portal.
- The machine does the collecting; the human only makes decisions.

## Users

- A single maintainer who runs Bastion on their own machine or home server
  and uses the web UI as the entry point to all modules.

## Platform requirements

### Modules
- A module is a self-contained feature area with its own backend logic, API endpoints,
  data, background jobs and UI pages.
- Modules plug into the platform through a defined module contract; the platform
  never contains module-specific code.
- A module works completely on its own: the application runs with any subset of
  modules enabled, including only one or none.
- Modules do not reference each other. If they ever need to cooperate, they do it
  only through the other module's public contracts.
- Each module owns its data; one module never reads or writes another module's tables.
- A whole module is enabled or disabled in configuration. A disabled module
  contributes no endpoints, jobs, navigation entries or pages.
- Inside a module, feature flags hide unfinished or optional functionality.
- Adding a new module does not require changes in other modules.
- Architecture rules and their enforcement: ADR 0002.

### Web UI shell
- One React application with shared layout and navigation.
- Navigation lists the enabled modules; each module contributes its own pages.
- A home page (the "headquarters" view) shows a summary card from each enabled module.

### Shared services
- Background jobs: modules that need them register scheduled and manually triggered jobs
  through a building block, not the platform core. Every job run is recorded in
  the module's own schema with its status, timing and errors.
- Audit: each run has a summary and a timeline of events viewable in the UI;
  technical logs go to the console and rolling files.
- Configuration, logging and health checks, shared by all modules.
- Database access and schema migrations, with a separate schema per module.
- LLM access: read-only MCP tools at `/mcp` that give the same data and statistics as the UI, each module
  registering its own (ADR 0021).

## Module: Housing (first module)

Replaces the legacy flat offers scraper.

- Collects housing offers: flats, houses and rooms, for rent or for sale (title, area, rooms, price, rent, agency, flags, description)
  from sources; each source is a separate, pluggable scraper.
- The user manages **search profiles** in the UI: which source to scrape and with what
  criteria (e.g. rent or buy, city, price range, rooms). Each run executes the enabled
  profiles. Several profiles can run side by side (e.g. rent in one city, buy in another).
- Requests are rate-limited with randomized delays between calls and follow the
  scraping rules (robots.txt, one request at a time per portal, no personal data), see `AGENTS.md`.
- Each source can be run from saved sample files instead of the live website
  (offline mode for development and tests).
- When parsing fails, the raw input and the error are saved for debugging,
  and the remaining sources keep running.
- Every run records its parameters and counts of new, unchanged and total offers.
- **Collecting:** new offers are collected during the day (every 10 minutes, by default from 06:00 until midnight): the
  newest listing pages while they show new offers (at most a few pages), then the detail pages of new and changed
  offers, then the derived data, so a new offer is complete about ten minutes after it appears. Every night one run brings
  the database in line with the whole portal: every listing page, offers gone from it marked removed, the detail pages of
  offers that changed. Each run has a time limit; detail pages it did not reach wait for the next run, newest first. On a
  new installation: import the places, then start the nightly run by hand; the imports of the next day or so fetch the
  remaining detail pages.
- Offers are unique per source by the source's external id. Changes to known offers
  are applied and recorded in a changelog.
- **Places:** every offer is linked to its place (town or village, with municipality, county
  and voivodeship) from a dictionary of Polish places loaded from Wikidata (CC0) on demand.
  Next to the official status the user sees a size by population, with thresholds from
  configuration. Matching is portal-neutral: each source turns its own location format into
  a hint that one matcher resolves.
- **Surroundings:** the offer card lists the nearest place of each fixed category (supermarket, InPost parcel locker,
  bus or tram stop, train or metro station, pharmacy, public parking, park, forest of 10 ha or more, gym, public swimming
  pool, cinema, bar, restaurant, clinic, hospital, industrial works as a warning) with its distance in a straight line
  from the offer's point, to the edge for an area, and a link to OpenStreetMap; the same comes through the API and MCP.
  The places come from the OpenStreetMap extract of Poland (Geofabrik, ODbL: shown with "© OpenStreetMap contributors",
  never committed or published), imported by a job every 3 months; every collecting run measures new and moved offers.
  A map on the card (MapLibre, vector tiles from OpenFreeMap fetched by the browser) shows the offer's point, its circle
  when the point is approximate, and the nearest place of each category with the category's icon, which opens it on
  OpenStreetMap. Walking times (a routing engine) and filters by distance on the offer list come later; the MCP ranking
  already takes distances (Ranking by preferences).
- **Duplicates of one seller:** offers of one seller that list one flat are stored as one flat (`offer_duplicate`,
  recalculated at the end of every collecting run): posted twice under the seller's same number, or listed again after
  the earlier listing was removed, with a nearly unchanged description. Both offers stay; the offer list, the filter
  counts and the statistics show the flat once, as its newest listing, marked with the number of its other listings and
  since when it has been on the market; the offer card lists every listing of the flat (the dates and prices of each). Offers of one seller listed at the same time under different numbers are different
  flats (units of one building with a template text).
- **Ranking by preferences:** a person tells an LLM what they want and how much each wish matters (must, important,
  nice, rather not, must not); one MCP tool ranks the listed offers by attractiveness for those wishes, each with a
  breakdown (the offer's value, its points, whether it is known) and the share of the wishes its data answers. Wishes
  are amenities, yes/no attributes, sets of values (building type, condition, heating, seller), ranges (monthly cost,
  price, area, rooms, floor, build year), distances (to the nearest place of a surroundings category, to a point such as an
  office, from the offer's town or village to the nearest town, county seat, voivodeship capital or metropolis) and the
  value-for-money score; must and must not drop only an offer known to break them, an unknown value keeps it, flagged. The
  wishes come with the request and are never stored; the ranking reads stored values only (all of Poland in under 0.7 s on
  a developer machine). Not yet: transparency, places, a UI.
- **Duplicates across sellers and portals:** offers that are probably the same flat listed by different agencies or on
  different portals are grouped, so the list shows one entry with links to every source. A grouping is a suggestion:
  the user can confirm or split it.
- Triage: browse, filter and sort offers (the view, e.g. page, sort order and filters, is part of the
  link, so a copied link opens the same view). Filters: place and voivodeship (or offers whose location
  matched no place; the place search also finds places without offers and shows them grayed out), the district
  and the neighborhood of a picked place (named as the portal names them; a picked district narrows its place, a picked
  neighborhood its district), size of the place
  (each size with the populations its configured thresholds cover), the highest seat it holds (voivodeship capital,
  county or municipality seat), price, total monthly cost, price per m², area, rooms, furnished, amenities by category (all or any of
  the picked, and amenities the offer page does not mention, as a portal lists only what a flat has), a price cut or raise seen in the
  changelog, what the detail page states (condition, window frames, energy class, building type and material, an attic, the
  seller type, renting to students), each list of values with "not stated" (fetched pages that leave it empty), and how exact
  the data is (an exact pin or a radius, where the rent comes from). The panel beside the list holds the everyday filters (new offers, location, prices, area, rooms, furnished) and
  applies each change at once; the rarer ones sit in a "more filters" window with a search, applied together with its
  "show N offers" button, and any of its sections can be pinned to the panel (kept per browser). Filters join with AND, the choices inside one filter with OR; each choice shows how many
  offers it would leave, and the filters in use show above the list, removable one by one. The total monthly
  cost is the price plus the admin rent (not utilities billed separately). The rent comes from the description when
  it states one amount below the price and the rent field is missing, nominal, implausible, lower by a tenth or more (the
  field often holds only the admin part) or above the price (a total or a typo); else from the rent field when it is
  plausible (also above the price when the text states nothing else: a low price with higher fees); else from one amount
  the description gives for the rent together with utilities ("opłaty administracyjne i media 900 zł", never instead of a
  plausible field, so an offer naming its utilities does not look dearer than a silent one); else from an amount above the
  price right after its own label ("odstępne 1500 zł + opłata na rzecz spółdzielni 1530 zł"); else from the description
  saying the rent is included or none ("czynsz w cenie", also in the title) (deterministic rules, no paid AI service; the
  rent's advances for heating, water and waste and an amount for a number of tenants count, while amounts per person, per
  m² or with a parking space, or before "+ czynsz" (the price) are left out); else a field of 0 or 1 zł counts as no rent; else the rent is estimated from the nearest offers of the same building
  type (by the pin, up to 10 within 2 km) blended with the most local groups of offers (country down to the
  neighborhood) and corrected for the area. A rent read from the description or estimated is marked wherever it
  shows (list, card, API with the quote or with the neighbors and the group used, and how many of each source in
  every summary). A cost whose rent is 0 or below 7 zł/m² (in the field, the description, "w cenie" or a field of 0) is
  incomplete: the tenant pays heating, water and waste, or the admin rent, on top by amounts the offer does not state
  ("bezczynszowe", "czynsz administracyjny opłaca właściciel", "+ czynsz do spółdzielni" with a field of 0); the list,
  the card and the API say so (complete, estimated, incomplete). Next to the cost, the API and MCP give the one monthly
  total the description states ("łącznie 2 766 zł miesięcznie + prąd", with its quote; at least the price, not the first
  amount of a sum, not paid once, not per person), never used in the cost or the score: a seller's total often holds
  utilities or a parking space, and letting it win would make an offer that lists them look dearer than a silent one.
  Every offer in the API and MCP, also on the list, carries the heating the portal states: with its own gas or electric
  heating the tenant usually pays for heating on top, so such a cost is lower than that of a flat whose rent holds it; the
  cost stays as it is (the score's pricing model already counts the heating).
  The cost of a listed offer follows the market with every collecting run; a removed offer keeps the cost of the time
  it was listed, so statistics over time compare each offer with its own market. Above the list,
  the typical price, price per m², rent (known rents only: the field or the description), total monthly cost and area of
  the filtered offers (median and the middle half), and
  quick picks for offers found in the last 24 hours or since the last visit; the price, price per m² and area
  filters show how the offers spread over the values. Every listed offer the statistics count, except one with an
  incomplete cost, gets a value-for-money score from 0 to 100: its place among all of them by expected / own total monthly cost (50 typical, more is better
  value). The expected cost comes from a pricing model of the counted offers (a median regression of ln(total monthly
  cost) on area, rooms, build year, floor, building type, condition, furnished, seller type, amenities, heating and an
  incomplete cost; these two stand for the bills a tenant pays on top, which the monthly cost leaves out), with
  voivodeship, place, district and neighborhood effects, small locations pulled toward their parent), moved by how far
  the offer's comparables lie from their own expected costs. An incomplete cost gets no score and is no comparable: the
  model learns what such costs leave out on average, but not how much one of them does, and they filled the top of the
  score (2026-12-09: 41% of the scores 98 to 100; of 30 of those read by hand, 11 left bills or the rent out). The
  comparables are the nearest offers the statistics count with a cost that is not incomplete (up to 20 within 25 km) with the same rooms (4 and more together) and an area at most 1.25 times larger
  or smaller, each flat once. The fewer comparables, the more the expected cost misses and the more it overrates
  unusual flats and small places (2026-12-09, each flat priced without itself: 8.7% with 20, 12.3% with 5 to 9, 19.3%
  with none, overrated by 16%), so the expected cost is corrected for that and the score is pulled toward 50 by how much
  more it misses (like a rating with few votes); below 10 comparables the score is marked approximate. So every offer
  with a complete cost gets a score, and the unsure ones do not fill the top. The list shows the score in five colored bands (below 20, 20–39, 40–60, 61–80, above 80),
  filters (quick picks 61+ and 81+) and sorts by it; the offer card gives the score with the expected
  and own monthly cost, and the comparables open as a list of their own. The score says whether a flat is cheap for
  what it is, not whether it is good (that needs the user's weights, place attractiveness). The offer card shows where the offer stands
  among its comparables (without a comparison: the same room count in the same place, or in the voivodeship when the
  place has too few): price per m², rent, total monthly cost, area and days listed against their median and middle half,
  and how many comparables have an estimated rent.
  Offers that are no flat for a monthly rent or whose numbers cannot be right are excluded from the statistics with a
  reason: left out of every statistic (each summary says how many and why), while they stay on the list with a mark, the
  card explains the reason, and a filter picks the counted offers and the left-out ones by reason (joined with OR). The market view ("Rynek") is a second view of
  the same filter as the offer list (the same URL query, one switch between them): a table compares the offers across
  where they are (places, districts, sizes of place, voivodeships) or what the flats are like (rooms, building type,
  build-year ranges, floor ranges, furnished): number of offers and, for the price, price per m², rent, total cost and
  area, the median with how far it can be trusted (a 95% interval, shown as ±%), the middle half and the middle 80%. It
  marks groups with fewer offers than a configured minimum (30) as uncertain, and a row opens exactly the offers of its
  group. The offer list filters by building type, build year and floor too. The same comparison is an MCP tool. Rules from the stored offers (deterministic, no paid AI service):
  a room in a shared flat (by the title), housing for workers (by the title, at any price: let per bed or to companies),
  a reserved flat or an office or shop (by the title), a price the text gives per person, with VAT on top or only for
  companies, or only for the first months with a higher regular price named,
  a parking space (by the title, small area or price), an area or a price that
  cannot be right (a few m², the area equal to the price, a token price, a sale price), and a price per m² far outside
  the usual ones of its group (Tukey's fences on ln(price per m²) by rooms in the place, else among places of the same
  size in the voivodeship, else in the country), told apart as an auction, workers' quarters, rent for renovation, a
  huge area typed wrong or an unusual price. Every collecting run ends by calculating the group statistics (rent rates,
  price fences) and every listed offer again, so the data is complete when the run ends. Change status (e.g. not interested,
  waiting, visit scheduled, still interested after visit), bookmark, add notes.
  Every manual change is recorded in the changelog.

## Module: Job offers (second module)

Replaces the legacy job offers scraper. Everything listed for housing applies,
with job-specific data (company, salary range, seniority, skills, contract type,
work mode) and statuses (e.g. applied, interview scheduled, rejected), plus:

- Search profiles use job-specific criteria (e.g. work mode, specialization, sorting).
  The legacy scraper hardcoded these combinations; here they are managed in the UI.
- Run statistics also count updated offers and can be viewed per run, per hour and per day.
- Duplicates across portals are grouped as for housing. The legacy scraper only
  flagged offers with the same checksum of company and title (`duplicate_possible`).

## Shared scraping toolkit

Both scraper modules need the same technical building blocks (HTTP/browser fetching,
rate limiting, offline sample files, error capture, storing every raw response
compressed per run with retention). These end up in a reusable
library that scraper modules use. It is not part of the platform core, because
non-scraper modules do not need it. The code starts inside the housing module
and is extracted into the library when the job offers module needs it.

## Security and privacy

- No secrets in the repository; configuration comes from TOML files (ADR 0008) and
  environment variables; secrets only from encrypted secret files (ADR 0010).
- The repository never contains real scraped data. Sample HTML/JSON used in tests
  contains no personal data.
- User-specific preferences (search criteria, locations, price ranges) are never
  stored in code or configuration files; they are data managed through the UI.
- Live scraping goes out only through a VPN, so the maintainer's IP address is not exposed
  to scraped portals. The check is provider-agnostic (Proton, plain WireGuard or any other
  VPN): before every live run the scraping toolkit asks the OS which interface traffic to the
  portal's host uses (`ip route get <host>`) and fails the run (fail closed) unless it is a tunnel
  (type `wireguard`/`tun`, or a name matching configurable prefixes, by default `wg`, `tun`, `proton`).
  On the server the app shares the network of a WireGuard container, so the same check works
  inside Docker (ADR 0019).
  The check is controlled by the `Scraping:RequireVpn` setting, `true` by default;
  it may be turned off only locally (e.g. when the whole machine sits behind a VPN router).
  Offline runs from sample files do not need a VPN. Bastion only checks the VPN;
  it never connects or disconnects it.

## Non-goals

- Running Bastion as a commercial product. It is open source under AGPL-3.0 (see `LICENSE`).
- Multi-user accounts, roles or a login for now. The data model has no concept of a
  user (no `user_id` columns); it is added in its own ADR if Bastion is ever hosted
  for several people.
- Third-party plugins: modules are developed in this repository.
- Bypassing CAPTCHAs or other explicit access restrictions of a website.
- Applying to jobs or contacting sellers automatically.
- Mobile apps.

## Acceptance criteria

- The platform hosts both scraper modules, and each can be disabled without affecting the other.
- Every capability of both legacy scrapers listed above is available in Bastion.
- A new module can be added without modifying the platform core or other modules.
- Each scraper source has tests that run against saved sample files, without network access.
- `master` builds and all tests pass in CI.

## Unresolved questions

- Feature flags (see ADR 0001 consequences).
- Should historical data from the legacy databases be migrated?
- Deployment details: Bastion and PostgreSQL run in Docker Compose on a headless home
  server, started by systemd (ADR 0010); setup and updates are in README ("Running on a
  server"); database backups are pulled to another machine (ADR 0020).
  The web UI has no login (single user, see AGENTS.md "Focus on the core problem");
  revisit only if Bastion is ever reachable from the internet.
- Duplicate matching across sellers and portals: which signals decide that two offers of different sellers are the
  same flat? Their texts differ (each agency writes its own), and the point, area, price and build year alone tell a
  flat poorly from its neighbors (2026-11-29). Photos are not used (decided 2026-11-30: downloading and comparing images
  costs too much for about 0.2% of the offers, and another agency's own photos would not match); the likely way is a
  probability from attribute weights (record linkage). Groups are stored, as for one seller. Postponed (2026-11-30) until
  the second portal of a module is added, when duplicates across portals make it worth it.
