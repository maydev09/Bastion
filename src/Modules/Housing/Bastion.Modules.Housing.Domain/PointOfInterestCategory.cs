namespace Bastion.Modules.Housing.Domain;

// What a point of interest is, a fixed set chosen by the maintainer (everyday needs, a single person's free time, just in
// case, a warning). Stored as integer in housing.point_of_interest.category; never change or reuse the values.
public enum PointOfInterestCategory
{
    Supermarket = 1,
    ParcelLocker = 2,
    TransitStop = 3,
    RailStation = 4,
    Pharmacy = 5,
    Gym = 6,
    SwimmingPool = 7,
    Park = 8,
    Forest = 9,
    Cinema = 10,
    Bar = 11,
    Restaurant = 12,
    Clinic = 13,
    Hospital = 14,
    Parking = 15,
    IndustrialWorks = 16,
}
