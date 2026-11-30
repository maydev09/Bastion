namespace Bastion.Modules.Housing.Domain;

// What the building's walls are made of. Stored as integer in housing.offer.building_material; never change the values.
public enum OfferBuildingMaterial
{
    Brick = 1,

    // Hollow ceramic or concrete blocks ("pustak").
    HollowBlock = 2,

    // Precast concrete panels of the large-panel blocks ("wielka płyta").
    LargePanel = 3,

    Concrete = 4,

    // Sand-lime brick ("silikat").
    SandLimeBrick = 5,

    ReinforcedConcrete = 6,

    // Aerated (cellular) concrete blocks ("beton komórkowy").
    AeratedConcrete = 7,

    // Expanded clay blocks ("keramzyt").
    ExpandedClay = 8,

    Wood = 9,

    Other = 10,
}
