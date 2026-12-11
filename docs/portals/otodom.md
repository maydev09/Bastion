# Otodom

- **Reviewed:** 2026-11-16
- **Module:** Housing

Checklist: `AGENTS.md`, "Data and privacy".

## Terms of service

[Terms](https://www.otodom.pl/regulamin) of Grupa OLX sp. z o.o., in force since 2024-02-17.

- §2.3 protects the content of the service, including ads: using it without written
  consent and aggregating and processing data from the service are not allowed.
- No clause mentions bots, crawlers, scraping or `robots.txt`.

## robots.txt

[robots.txt](https://www.otodom.pl/robots.txt) has one group, `User-agent: *`, with `Allow: /`.

- Search results (`/pl/wyniki/...`) and offer pages (`/pl/oferta/...`) are allowed.
- Disallowed: map view (`?...map=1`), `/oferta/kontakt/`, `/m/oferta/abuse/`.
- No `Crawl-delay`. `Content-Signal: search=yes, ai-input=yes, ai-train=no`.

## Account

Not needed: search results and offers are public. The scraper does not log in.

## Personal data

Ads of private owners can contain names, phone numbers and photos of people. The listing
data we store (title, URL, price, area, rooms) contains none; the UI links to the offer
on Otodom for contact details.

In `__NEXT_DATA__` each listing item has `advertOwner` (name, contacts, photo) and
`organisationAssignedMember` (first and last name, ids and photo of an agency's agent);
`shortDescription` is free text. `pageProps` also holds our own `userSessionId`,
`unconfirmedUserAuthToken` and the ad-tracking `cookiesCategorisation.dfp_user_id`. The offer cards in the HTML repeat the names. `OtoDomAnonymizer`
masks the names, photos, contacts in free text and session values before a raw page is stored;
the other fields of these objects (ids, types) stay. Sellers hide phone numbers in descriptions (`572x540x993`,
`.6.0.0 .1.0.0`, `7- 9-4-...`, `600*100*200`, `tel.600 100 200`), so in free text (descriptions) any nine digits with up to
three separators between them are masked, and a number after + or 00; the HTML around the data is full of such numbers
(timings, drawings, file names), so there only the numbers found in the free text and plainly written ones are masked.
Measured 2026-12-11 on 38 130 local offers: 1 840 offers with numbers the earlier rule missed, no price, area or date
among them; an agency's 9-digit offer number written in the text ("pytaj o ofertę numer ...") is masked too. A number
disguised further (digits as words, "OO" for zeros, "|", "^", "=", four separators or more; a few dozen offers) is left as
it is (maintainer 2026-12-11): every rule can be dodged, and wider rules start to mask prices.

The detail page's `ad.owner` is the seller's account: a numeric `id` and a `type` (`agency`, `private`, `developer`),
also for a private person. Bastion stores the id and the type with the offer (`offer.seller_id`, `seller_type`) to
recognize one flat listed more than once by the same seller; never the name, phone or photo.
`ad.referenceId` is the seller's own number of the offer (an agency's system), filled in about 80% of agency offers and
6% of private ones (2026-11-29). An agency gives one number to one listing: the same number twice at the same time is the
same flat posted twice, but a flat listed again after its listing was removed gets a new number (e.g. `100877`, then
`540567`, then `255632`), and the units of one building often share a template text under consecutive numbers
(`1877-5`, `1873-5`).

## Anti-bot measures

Reported by others: `403` for requests from data centers (e.g. GitHub Actions runners).
Not seen on our runs through the VPN.

## Removed offers

The page of a removed offer answers `410 Gone` (seen 2026-11-22): no redirect, a page saying the
ad is no longer available (the property may have a new owner or tenant) and similar offers below.
Offers listed in the nightly scan answered so the same day. The listing never showed an offer
again after its page answered `410` (checked 2026-11-22), so `410` is final.

Except once: one offer answered `410` to three attempts (2026-11-21 and 22), yet stayed in the
listing and opened normally on 2026-11-24. So `410` is almost always final, but not always.
An offer it hides like this is marked removed and listed again by the next import or scan that sees it.

A `404` was seen once (2026-11-21), for an offer that stayed in the listing: three attempts within
a few hours answered `404`, and the next day the page answered `200` with the active offer. So a
`404` can be temporary (perhaps while the ad is edited or moderated) and is not a removal.
That is why an offer whose attempts ran out is tried again a day later (`RetryAfterHours`).

## Amenities

The detail page lists amenities as ticked values in groups, in `ad.additionalInformation`
(`{"label": "extras_types", "values": ["extras_types::balcony"]}`; security values look like
`security_types-102::monitoring`) and again in `ad.attributes`. Groups: `extras_types`,
`equipment_types`, `media_types`, `security_types`. A value is either listed or absent: there is no
"no" (not even for `non_smokers_only`: no page says smoking is allowed). The listing page shows only a few of them as tags.

What the listing itself offers is stored the same way, as amenities of the category Listing: a floor plan
(`ad.floorPlans`, image links; about 17% of pages), a video (`ad.links.videoUrl`, 5%), a virtual tour
(`ad.links.walkaroundUrl`, 3.5%; an empty string when there is none) and remote service (the characteristic
`remote_services` = `1`, 12%; the seller handles the rental remotely).

There is no furnished field: furniture is the value `furniture` among `equipment_types` (in older
pages also among `extras_types`). Of 19 285 detail pages (production, 2026-11-22) 80.2% list
furniture, 5.7% list other equipment without it (so the flat is unfurnished) and 14.1% list no
equipment (not stated).

`ad.attributes.rent_to_students` (about 21% of pages, 2026-11-30) is `1` (yes), `0` (no) or, on about 1% of
them, `y`, which the page shows as "no" although the seller probably meant yes; Bastion keeps `y` unknown.

Not stored: `extended_seller_type` (`private_person`, `agency`, `rental_management_agency`, `developer`,
`flipper`; the owner's `type` covers it), `posting_form_version`, `openDay`, and `ad.enrichment.aiParamsList`
(values Otodom's AI read from the description; the accepted ones are already among the attributes).

## Values chosen from a list

Values of the detail page's `characteristics` seen on the detail pages fetched on 2026-11-24 (production):
- `building_type`: `block`, `apartment`, `tenement`, `house`, `ribbon` (terraced house), `other`, `infill`,
  `loft`;
- `heating`: `urban`, `gas`, `boiler_room`, `electrical`, `other` (`tiled_stove` was seen earlier);
- `construction_status`: `ready_to_use`, `to_completion`, `to_renovation`;
- `floor_no`: `cellar`, `ground_floor`, `floor_1` … `floor_10`, `floor_higher_10` (about 2% of pages) and
  `garret`. The last two give no floor number, so the floor stays empty and `floor_position` says where the
  flat lies;
- `windows_type` (65% of pages, 2026-11-30): `plastic`, `wooden`, `aluminium`;
- `building_material` (47%): `brick`, `breezeblock` (hollow block, "pustak"), `concrete_plate` (large panel,
  "wielka płyta"), `concrete`, `silikat`, `reinforced_concrete`, `cellular_concrete`, `hydroton` (expanded clay),
  `wood`, `other`;
- `energy_certificate` (15%): `aplus`, `a`, `b`, `bminus`, `c` … `g`, `exempt`;
- among the amenities also `equipment_types::tv`, `media_types::phone`, `security_types-102::alarm` and
  `security_types-102::roller_shutters`.

Each field is missing on some pages: the seller did not fill it in (for example the build year on about 30%
of pages, the date the flat is available on about a third).

## Values typed by sellers

Numbers in the detail page's `characteristics` are what the seller typed, unchecked. On 2026-11-23 an
offer had `build_year` = `195014` (probably 1950); it did not fit the database column and stopped the
details fetch. The parser keeps only plausible numbers (build year 1000-2100, building floors 0-100,
location radius 0-100000 m) and stores any other value as written in `housing.offer.rejected_values`, by
column name.

The admin rent (`rentPrice`, "czynsz") is typed the same way. On 2026-11-25 (27 751 listed offers): 87% state
one, 4% state 0 and 13% leave it empty. A stated 0 is a choice of the seller but means different things: of
1 201 such offers, 182 say "no rent" or "included" in the description, 144 name a fee there, and the rest say
nothing. Real rents range from about 2 zł/m² (a small fee) to about 50 zł/m² (luxury apartments, small studios
with utilities included); the clear mistakes are a rent equal to the price (91, typed twice), above 100 zł/m²
(13, e.g. 132 876 zł) and below 1 zł/m² (16, e.g. 20 zł). A rent above the price is often real ("odstępne"
plus a high cooperative rent). The form requires a value, so about 170 offers type 1 zł; like 0, it means
included, none or not filled in (12 sampled: 3 state the rent in the description, 5 say included, 4 nothing).
The parser keeps every value as typed. The empty field does not mean no rent: 7 of 8 sampled descriptions state
one. The description often names the admin rent ("czynsz administracyjny: 544,08 zł", "950 zł czynsz do wspólnoty") or
says there is none ("bezczynszowe", "w tym czynsz administracyjny"). Full scan of the stored detail pages
(2026-11-26, 27 714 listed offers) with the rules in `RentInDescription`: where both exist, the amount read equals
the field in 90% of offers (94% within 10%; most of the rest add parking or a repair fund to the field). Of the
1 368 offers with 0 or 1 zł, the description gives an amount for 177 and says included or none for 336; of 3 436
with an empty field, an amount for 606 and none for 269. A manual review of samples found that a 0 with a silent
description is more often no rent (about half) than a hidden one (about a fifth), while an empty field hides a rent
in about 60% of offers. The monthly cost uses these facts (`MonthlyCostService`); the stated value is never changed.

## Districts

`location.reverseGeocoding.locations` lists the levels of an offer's location: `voivodeship`, sometimes `county`
and `commune`, `city_or_village`, then `district` and `residential` (a neighborhood inside the district), each with an
`id` (the path in OtoDom's URL spelling) and a `name`. Counted on the stored listing pages of 2026-11-25 (27 759
listed offers): a district on 86%, a neighborhood on 62%. Every offer in the big cities has a district, but the
levels differ by city: Warsaw and Kraków have their 18 official districts, Wrocław, Poznań and Łódź only the 5
large historical ones (the neighborhoods are finer), Gdańsk about 35 smaller ones and no neighborhoods. Some towns
(Grudziądz, Płock) and most villages have neither. One `id` always had the same name. A neighborhood never came
without a district.
