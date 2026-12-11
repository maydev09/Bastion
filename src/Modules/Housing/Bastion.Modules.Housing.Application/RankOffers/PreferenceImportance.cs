namespace Bastion.Modules.Housing.Application.RankOffers;

// How much a preference matters, in the words people use. Must and MustNot drop an offer only when its value is known to
// break them; an unknown value keeps it, flagged.
public enum PreferenceImportance
{
    Must,
    Important,
    Nice,
    RatherNot,
    MustNot,
}
