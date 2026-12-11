using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Bastion.Modules.Housing.Application.StatisticsExclusions;

// What an offer's title and description tell of its kind (rules read on the stored offers, 2026-11-27). The words alone
// are weak: "miejsce postojowe" is mostly a flat with a parking space, "dla firm" an ordinary flat, so StatisticsExclusionService
// uses them only together with numbers that do not fit a flat.
public static partial class OfferText
{
    // A room in a shared flat: a title that starts with it ("Pokój do wynajęcia", "Pokoje dla studentów"), a phrase that
    // offers one anywhere ("Od zaraz pokój w mieszkaniu 3 pokojowym", "Wynajmę pokój", "pokój jednoosobowy"), or one room
    // in a title that names no flat ("Nowoczesny pokój w centrum", "Komfortowy jednoosobowy pokój nr 3"). Not a room of a
    // flat named in its title ("3 POKÓJ DO PRACY", "pokój dla dziecka", "Szwoleżerów 1 pokój 22 m2"), nor "Pokój z osobną
    // kuchnią", "Duży pokój, oddzielna kuchnia" or "Pokój/Kawalerka", which are flats of one room; a shared kitchen ("Pokój z
    // wspólną kuchnią") keeps it a room.
    public static bool IsRoom(string title) =>
        (Room().IsMatch(title) || LoneRoom().IsMatch(title)) && !FlatOfOneRoom().IsMatch(title);

    // A parking space or a garage, and no word of a flat ("Mieszkanie 2-pokojowe z garażem" is a flat).
    public static bool IsParking(string title) => Parking().IsMatch(title) && !Flat().IsMatch(title);

    public static bool IsAuction(string? description) => Auction().IsMatch(Clean(description));

    // Housing for workers by its title ("Kwatery pracownicze", "Mieszkanie dla 8 pracowników", "Noclegi", "18 miejsc", "do 12 os."):
    // let per bed or to companies, another market than a flat for its tenant (2026-12-07: 58 of 26 022 listed offers besides
    // the rooms, as many far below as far above the usual prices). Not a flat that also welcomes workers ("dla studentów lub
    // pracowników"), one for one worker ("dla pracownika") or up to 4 people ("dla 2 osób"), a family of five ("dla 5
    // osobowej rodziny"), parking spaces ("do 10 miejsc parkingowych"), a council flat ("kwaterunkowe") or the street
    // "Kwatery Głównej".
    public static bool IsWorkersHousing(string title) => WorkersHousing().IsMatch(title);

    // Workers' quarters, or a price per person or bed.
    public static bool IsPerPerson(string title, string? description) =>
        PerPersonTitle().IsMatch(title) || PerPersonDescription().IsMatch(Clean(description));

    public static bool IsRentForRenovation(string title, string? description) =>
        ForRenovation().IsMatch(title) || ForRenovation().IsMatch(Clean(description));

    // Reserved for someone already ("REZERWACJA", "[Rezerwacja]", "Zarezerwowane"); not "przy Rezerwacie" (a nature reserve).
    public static bool IsReserved(string title) => Reserved().IsMatch(title);

    // An office or a shop, not a flat: "Lokal użytkowy 21 m²", "Biuro w Centrum", "Lokal do wynajęcia pod biuro". A flat
    // that may also be an office names the flat ("Mieszkanie lub biuro", "3 pokoje na biuro", "Lokal użytkowy o funkcji
    // mieszkaniowej") or says so ("Również na biuro", "opcja biura") and stays one; a study ("gabinet") is a room of a flat.
    public static bool IsCommercialUnit(string title) => CommercialUnit().IsMatch(title) && !Dwelling().IsMatch(title);

    // The price is per person or bed: "1000 zł od osoby", "cena od 800 zł/ osoba". Fees per person ("śmieci 35 zł/os.") are
    // other amounts, so only the price itself counts.
    public static bool IsPricePerPerson(decimal price, string? description) =>
        FindPriceAmounts(price, Clean(description)).Any(amount => PricePerPersonAfter().IsMatch(amount.After));

    // A private person cannot rent it at its price: it is let only to companies ("wynajem tylko dla firm", "wyłącznie na
    // fakturę"), or VAT comes on top of the price ("3 900 netto + 23% VAT", "6500 + 23% VAT"). Not a commission of one
    // month's rent ("prowizja: 2 550 + 23% VAT (płatna jednorazowo)"), nor VAT that only companies pay ("2200 netto (dla
    // osób prywatnych) +23 % vat (dla firm)", "3 500 netto + vat 23%, osoby prywatne 3 500 zł (zwolnione z vat)").
    public static bool IsForCompanies(decimal price, string title, string? description)
    {
        var text = Clean($"{title}. {description}");
        return CompaniesOnly().IsMatch(text)
            || FindPriceAmounts(price, text).Any(amount =>
                VatOnTop().IsMatch(amount.After)
                && !FeeBefore().IsMatch(amount.Before)
                && !VatOnlyForCompanies().IsMatch(amount.After));
    }

    // The price holds only for the first months or a season, and the text names the regular one: "cena obowiązuje przy 3
    // pierwszych miesiącach, potem 3200 pln", "grudzień 2026 r. – jedynie 2 000 pln (...) od stycznia 2027 r. 2 800 zł",
    // "pierwsze 3 miesiące za 1499 zł", "tylko 1500 zł - czynsz najmu - przez pierwsze 6 miesięcy", "promocja do maja:
    // 2200 zł" after "czynsz najmu całoroczny 2 500 zł".
    public static bool IsPromotion(decimal price, string title, string? description)
    {
        var text = Clean($"{title}. {description}");
        if (!PromotionWord().IsMatch(text))
        {
            return false;
        }

        foreach (var amount in FindPriceAmounts(price, text))
        {
            if (FirstMonthsBefore().IsMatch(amount.Before) || FirstMonthsAfter().IsMatch(amount.After))
            {
                return true;
            }

            if (RegularPrice().Matches(amount.After).Concat(RegularPriceBefore().Matches(amount.Before))
                .Any(regular => ReadAmount(regular) is var value && value >= price * 1.03m && value <= price * 2))
            {
                return true;
            }
        }

        return false;
    }

    // An amount of the text equal to the price (to 1%), with the words just before and after it.
    private sealed record PriceAmount(string Before, string After);

    private const int AmountContext = 200;

    private static IEnumerable<PriceAmount> FindPriceAmounts(decimal price, string text)
    {
        foreach (Match amount in Amount().Matches(text))
        {
            if (Math.Abs(ReadAmount(amount) - price) > price * 0.01m)
            {
                continue;
            }

            var start = Math.Max(0, amount.Index - AmountContext);
            var end = amount.Index + amount.Length;
            yield return new PriceAmount(text[start..amount.Index], text[end..Math.Min(text.Length, end + AmountContext)]);
        }
    }

    // "1 500", "1.500" and "1500" are thousands; ",08" are grosze.
    private static decimal ReadAmount(Match amount)
    {
        var whole = decimal.Parse(amount.Groups["whole"].Value.Replace(" ", "").Replace(".", ""), CultureInfo.InvariantCulture);
        var fraction = amount.Groups["fraction"].Value;
        return fraction.Length == 0 ? whole : whole + decimal.Parse(fraction.PadRight(2, '0'), CultureInfo.InvariantCulture) / 100;
    }

    private static string Clean(string? text) =>
        text is null ? "" : Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(text, " ")).Replace(' ', ' '), " ");

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(
        @"^\W*pok[oó]j\b|^\W*pokoje\s+(?:w|do|na|dla)\b|\bwynajm[ęe]\s+pok[oó]j\b|\bpok[oó]j\s+(?:do|na)\s+wynaj|\bpok(?:[oó]j|oje)\s+(?:jedno|dwu)osob|\bza\s+pok[oó]j\b|\bpok[oó]j\s+(?:\S+\s+){0,3}w\s+(?:\S+\s+){0,2}mieszkani|\bpok[oó]j\s+dla\s+(?:student|os[oó]b|pracown|pani\b|pana\b|kobiet|m[eę][żz]czyzn|pary)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Room();

    // "pokój" with no number before it ("1 pokój", "1-pokój", "możliwy 4 osobny pokój") and no word of a flat in the title.
    [GeneratedRegex(
        @"^(?!.*(?:mieszka|kawaler|apartam|studio|pokoje|pokoi|pokojow|\bpok\.|\bdom\b|\bm[1-5]\b|biur|lokal)).*(?<!\d[\s,-]*(?:osobny[\s,]+)?)\bpok[oó]j\b(?!\s+(?:do\s+pracy|dla\s+dzieck))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LoneRoom();

    [GeneratedRegex(
        @"^(?!.*wspóln).*?(?:\bpok[oó]j\s+(?:z|i|\+)\s+(?:\w+\s+)?(?:osobn\w*\s+|oddzieln\w*\s+)?(?:kuch|aneks)|(?:osobn|oddzieln)\w*\s+kuch|kawaler|studio|\bapartament\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FlatOfOneRoom();

    [GeneratedRegex(@"mieszka|kawaler|apartament|studio|pok[oó]j|pokoi|pokoje|pokojow", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Flat();

    [GeneratedRegex(@"\bmiejsc[ea]\s+(?:postojow|parkingow)|\bgaraż", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Parking();

    // The municipal companies auction the debt of a flat ("Minimalna kwota wierzytelności do licytacji: 12 700 zł") or let
    // it by tender ("konkurs na najem", "wadium").
    [GeneratedRegex(@"licytacj|przetarg|konkurs\w*\s+na\s+najem|kwot\w*\s+wierzytelności|wadium",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Auction();

    [GeneratedRegex(
        @"\bkwater(?!unk)\w*\b(?!\s+główn)|pracownicz|\bnocleg|\bhostel|\b(?:dla|pod)\s+(?:(?:twoich|swoich|firm\w*|i|max\.?\s*\d+(?:\s*-\s*\d+)?)\s+)*pracownik[oó]w|\b(?:dla|do|max\.?)\s*(?:[5-9]|\d{2})(?:\s*[-/]\s*\d+)?\s*(?:os(?:\.|\b|[oó]b\b|oby\b)|pracown|łóż|miejsc(?!\w*\s+(?:parking|postoj)))|\b(?:[5-9]|\d{2})(?:\s*[-/]\s*\d+)?\s*(?:łóż|miejsc(?!\w*\s+(?:parking|postoj)))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WorkersHousing();

    [GeneratedRegex(@"pracowni|kwater|noclegow|hostel|\bdla\s+firm|\bdla\s+\d+\s*(?:os|pracown)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PerPersonTitle();

    // "35 zł od osoby", "650 zł/os.", "500 zł za łóżko".
    [GeneratedRegex(@"kwatery\s+pracownicze|najem\s+pracowniczy|\d\s*(?:zł|pln)\s*(?:/|za|od)\s*(?:os\.|osob|łóżk)|\bod\s+osoby",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PerPersonDescription();

    // "najem za remont", "w zamian za prace remontowe".
    [GeneratedRegex(@"\bza\s+remont|\bw\s+zamian\s+za\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForRenovation();

    [GeneratedRegex(@"\brezerwacj|\bzarezerwowan", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Reserved();

    [GeneratedRegex(
        @"\blokal\w*\s+(?:biurow|usługow|użytkow|handlow|komercyj)|(?<!(?:również|też|także|opcja|lub|albo|możliwość|ewentualnie)\s+(?:na\s+|pod\s+)?)\bbiur[oa]\b|\bmagazyn|\bpowierzchni\w*\s+biurow",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CommercialUnit();

    [GeneratedRegex(
        @"mieszka|kawaler|apartam|studio|penthouse|sypialn|pok[oó]j|pokoi|pokoje|pokojow|\d\s*pok\b|rodzin|\bdom\b|\bm[1-5]\b|lokum",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Dwelling();

    // An amount, not a part of a longer number or a date ("12.2026").
    [GeneratedRegex(@"(?<![\d.,])(?<whole>\d{1,3}(?:[ .]\d{3})+|\d+)(?:,(?<fraction>\d{1,2}))?(?![\d.,]\d)")]
    private static partial Regex Amount();

    [GeneratedRegex(
        @"^\s*(?:zł|zl|pln)?\s*(?:miesięcznie\s*)?(?:/\s*(?:os\b|osob)|(?:za|od|na)\s+(?:os\.|osob\w*|łóżk\w*|głow\w*))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PricePerPersonAfter();

    [GeneratedRegex(
        @"(?:tylko|wyłącznie)\s+(?:i\s+wyłącznie\s+)?(?:(?:dla|na)\s+(?:firm|faktur)|firm[aęy]?\s+(?:z\s+)?fv\b|fv\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompaniesOnly();

    // "+ 23% VAT", "netto + vat", "netto (+ 23 % vat)", "plus 23%vat", "netto / 12 054 zł brutto".
    [GeneratedRegex(
        @"^\s*(?:zł|zl|pln)?\s*(?:/\s*(?:mies\w*|m-c|mc)\.?\s*)?(?:miesięcznie\s*)?(?:netto\s*(?:/\s*(?:mies\w*|m-c|mc)\.?\s*)?(?:miesięcznie\s*)?)?(?:\(\s*)?(?:\+|plus)\s*(?:\d+\s*%\s*)?vat|^\s*(?:zł|zl|pln)?\s*netto\b[^.;]{0,30}(?:vat|brutto)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VatOnTop();

    // The amount is a fee to the agency, not the rent ("Prowizja dla agencji jednomiesięczny czynsz tj.: 1950 zł + vat",
    // "one-time agency fee: 3240 zł + vat"), or the price for companies next to the one for private persons ("Czynsz najmu dla
    // firmy 3600 zł + VAT", "W przypadku najmu z fakturą VAT czynsz wynosi 3 900 zł netto + 23% VAT", "przy najmie usługowym").
    [GeneratedRegex(
        @"(?:prowizj|wynagrodzeni|pośrednict|abonament|za\s+przygotowanie|opłat\w*\s+(?:dla|za)\s+biur|biur\w*\s+nieruchomości|równowartoś|jednoraz|agency\s+fee|commission)[^;!?]{0,70}$"
        + @"|(?:dla\s+firm|na\s+cele\s+biurow|faktur|usługow)[^;!?]{0,40}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FeeBefore();

    [GeneratedRegex(
        @"^[^.;]{0,80}?(?:jednoraz|zwolnion|prywatn|dla\s+firm|na\s+firm|w\s+przypadku\s+firm|za\s+przygotowanie|prowizj)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VatOnlyForCompanies();

    [GeneratedRegex(
        @"promocj|promocyjn|\bpierwsz\w*\s+(?:\d|dwa|trzy|cztery|sześć)\s*(?:miesi|m-c)|\b\d\s+pierwsz\w*\s+miesi|\bprzez\s+(?:pierwsze\s+)?(?:\d|dwa|trzy|cztery|sześć)\s*miesi",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PromotionWord();

    // "pierwsze 3 miesiące za 1499", "przez pierwsze 2 miesiące: 2000"; after the amount: "1500 zł - czynsz najmu - przez
    // pierwsze 6 miesięcy".
    [GeneratedRegex(
        @"(?:\bpierwsz\w*\s+(?:\d|dwa|trzy|cztery|sześć)\s*(?:miesi\w*|m-c)|\b\d\s+pierwsz\w*\s+miesi\w*)[^.;\d]{0,30}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirstMonthsBefore();

    [GeneratedRegex(
        @"^[^.;\d]{0,40}?\bpierwsz\w*\s+(?:\d|dwa|trzy|cztery|sześć)\s*(?:miesi|m-c)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirstMonthsAfter();

    // The regular price after the promotional one: "potem 3200 pln", "od stycznia 2027 r. – czynsz najmu 2 800 zł", "zamiast 2700 zł".
    [GeneratedRegex(
        @"(?:potem|następnie|później|po\s+(?:tym|promocji|okresie)|od\s+(?:stycznia|lutego|marca|kwietnia|maja|czerwca|lipca|sierpnia|września|października|listopada|grudnia|kolejn\w*|następn\w*)|standardow\w*|regularn\w*|normaln\w*|docelow\w*|zamiast)[^.;\d]{0,40}(?:\d{4}\s*r\.?[^.;\d]{0,40})?(?<whole>\d{1,3}(?:[ .]\d{3})+|\d{3,5})(?:,(?<fraction>\d{1,2}))?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegularPrice();

    // The regular price before the promotional one: "czynsz najmu całoroczny 2 500 zł uwaga: promocja do maja:".
    [GeneratedRegex(
        @"(?:całoroczn\w*|standardow\w*|regularn\w*|normaln\w*)[^.;\d]{0,30}(?<whole>\d{1,3}(?:[ .]\d{3})+|\d{3,5})(?:,(?<fraction>\d{1,2}))?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegularPriceBefore();
}
