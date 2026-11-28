namespace Bastion.Modules.Housing.Application.MarketStatistics;

// What the market comparison groups the offers by.
public enum MarketGroupBy
{
    Place = 1,
    // The districts of the places; the offers of a place without a district form one group of that place.
    District = 2,
    PlaceSize = 3,
    // 1, 2, 3 and 4 or more rooms.
    Rooms = 4,
    Voivodeship = 5,
    BuildingType = 6,
    // Ranges of build year: up to 1944, 1945-1969, 1970-1989, 1990-2009, 2010-2019, 2020 or later.
    BuildYear = 7,
    // The cellar, the ground floor, floors 1-3, 4-6 and 7-10 (the portal gives no exact floor above 10).
    Floor = 8,
    Furnished = 9,
}
