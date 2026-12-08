using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace Bastion.Modules.Housing.Application.MonthlyCosts;

// The admin rent an offer's text states ("czynsz administracyjny: 544,08 zł", "+ czynsz 900 zł", "950 zł czynsz do
// wspólnoty"), or that it is included or there is none ("czynsz administracyjny w cenie", "w tym czynsz administracyjny",
// "bezczynszowe"). Only labels that always mean the admin rent count; "czynsz najmu" is the price.
// Precision over recall: an amount per person, per m² or with utilities billed by usage ("(media + Wi-Fi)", "w tym prąd")
// is left out, and the monthly cost takes no rent from a text with two different amounts. Advances for heating, water and
// waste are part of the rent ("650 zł, w tym zaliczka na c.o.", "870 zł (woda, c.o., śmieci)"), and so is an amount for a
// number of tenants ("780 zł (1-2 os.)"), unlike one per person ("300 zł/os.").
public static partial class RentInDescription
{
    // Quote: the words around the amount, as the text writes them, so the user can check it.
    public sealed record Mention(decimal Amount, string Quote);

    // Amounts: every admin rent the text states, in its order; Included: the text says the rent is in the price or there is none.
    public sealed record Reading(IReadOnlyList<Mention> Amounts, bool Included, string? IncludedQuote);

    private const int LookAhead = 140;

    public static Reading Read(string? title, string? description)
    {
        var text = Clean($"{title}. {description}");
        // A list of "amount - item" ("2700 PLN - czynsz najmu 600 PLN - czynsz administracyjny 100 PLN - zaliczka na prąd"):
        // the amount of an item stands before its label, and the one after the label is the next item's.
        var isAmountFirstList = AmountFirstList().IsMatch(text);
        var amounts = new List<Mention>();
        string? includedQuote = null;
        foreach (Match label in Label().Matches(text))
        {
            var rest = text.Substring(label.Index + label.Length, Math.Min(LookAhead, text.Length - label.Index - label.Length));
            if (Included().Match(rest) is { Success: true } included)
            {
                includedQuote ??= Quote(text, label.Index, label.Length + included.Length);
                continue;
            }

            if (isAmountFirstList && ListedAmount().Match(text[Math.Max(0, label.Index - 40)..label.Index]) is { Success: true } listed)
            {
                // The item runs up to the next amount: "czynsz administracyjny (w tym zaliczki na wszystkie media) 1 000 PLN".
                var digit = rest.AsSpan().IndexOfAnyInRange('0', '9');
                var listedItem = digit < 0 ? rest : rest[..digit];
                if (!PerPerson().IsMatch(listedItem) && !WithUtilities().IsMatch(listedItem) && !WithParking().IsMatch(listedItem)
                    && !UtilitiesAfterLabel().IsMatch(listedItem) && ReadAmount(listed) is var listedAmount and > 0)
                {
                    var listedStart = Math.Max(0, label.Index - 40) + listed.Index;
                    amounts.Add(new Mention(listedAmount, Quote(text, listedStart, label.Index + label.Length - listedStart)));
                }

                continue;
            }

            if (AmountAfter().Match(rest) is { Success: true } after)
            {
                // The words up to the amount, and those after it up to the end of its item ("…700 zł - Zaliczka na prąd" is
                // the next item, not the rent's).
                var gap = rest[..after.Groups["whole"].Index];
                var tail = rest[(after.Index + after.Length)..];
                tail = tail[..FindItemEnd(tail)];
                if (PerPerson().IsMatch(gap) || PerPerson().IsMatch(tail) || PerM2().IsMatch(tail)
                    || Utilities().IsMatch(gap) || UtilitiesAfter().IsMatch(tail) || WithUtilities().IsMatch(gap + tail)
                    || ParkingAfter().IsMatch(tail) || WithParking().IsMatch(gap + tail) || AdvanceNamedAfter().IsMatch(tail))
                {
                    continue;
                }

                var value = ReadAmount(after);
                var quote = Quote(text, label.Index, label.Length + after.Index + after.Length);
                if (value == 0)
                {
                    includedQuote ??= quote;
                }
                else
                {
                    amounts.Add(new Mention(value, quote));
                }

                continue;
            }

            // "950 zł czynsz do wspólnoty", "+ 750 czynsz administracyjny": the amount right before the label. Before
            // "+ czynsz" or "+ opłaty eksploatacyjne" it is the price ("1150 zł + opłata eksploatacyjna"); a year after
            // "w" or "roku" is a date ("odmalowane w 2024 Czynsz dla spółdzielni…").
            var start = Math.Max(0, label.Index - 40);
            var item = rest[..FindItemEnd(rest)];
            if (!IsAddedToPrice(text, label)
                && !WithUtilities().IsMatch(item)
                && !UtilitiesAfterLabel().IsMatch(item)
                && !WithParking().IsMatch(item)
                && AmountBefore().Match(text[start..label.Index]) is { Success: true } before
                && ReadAmount(before) is var amountBefore and > 0
                && !IsYear(text[start..(start + before.Index)], before, amountBefore))
            {
                amounts.Add(new Mention(amountBefore, Quote(text, start + before.Index, label.Index + label.Length - start - before.Index)));
            }
        }

        if (includedQuote is null && NoRent().Match(text) is { Success: true } noRent)
        {
            includedQuote = Quote(text, noRent.Index, noRent.Length);
        }

        return new Reading(amounts, includedQuote is not null, includedQuote);
    }

    // "Bezczynszowe": the building has no housing community or cooperative to pay, so the tenant pays heating, water and
    // waste by their own bills; the rent field may hold them or only a small fee.
    public static bool IsWithoutAdminRent(string? title, string? description) =>
        WithoutAdminRent().IsMatch(title ?? "") || WithoutAdminRent().IsMatch(description ?? "");

    // A bare year after a word of a date ("w 2024", "od roku 2019"); "+ 1950 czynsz administracyjny" is an amount.
    private static bool IsYear(string textBefore, Match amount, decimal value) =>
        !amount.Groups["currency"].Success && amount.Groups["whole"].Length == 4 && !amount.Groups["fraction"].Success
        && value is >= 1900 and <= 2100 && DateWordBefore().IsMatch(textBefore);

    // The label follows a "+" or "plus": what it names comes on top of the amount before it.
    private static bool IsAddedToPrice(string text, Match label) =>
        PlusLabel().IsMatch(label.Value) || PlusBefore().IsMatch(text[Math.Max(0, label.Index - 10)..label.Index]);

    // Where an item of a list ends: a semicolon, a bullet, or a full stop or a dash before a capital letter.
    private static int FindItemEnd(string text)
    {
        var end = ItemSeparator().Match(text);
        return end.Success ? end.Index : text.Length;
    }

    // Descriptions are stored as safe HTML: tags and entities go, spaces are joined.
    private static string Clean(string text)
    {
        var plain = WebUtility.HtmlDecode(Tags().Replace(text, " ")).Replace('\u00a0', ' ');
        return Spaces().Replace(plain, " ").Trim();
    }

    // "1 500", "1.500" and "1500" are thousands; ",08" or ".5" are grosze.
    private static decimal ReadAmount(Match amount)
    {
        var whole = decimal.Parse(amount.Groups["whole"].Value.Replace(" ", "").Replace(".", ""), CultureInfo.InvariantCulture);
        var fraction = amount.Groups["fraction"].Value;
        return fraction.Length == 0 ? whole : whole + decimal.Parse(fraction.PadRight(2, '0'), CultureInfo.InvariantCulture) / 100;
    }

    // From the label on, with a few words after the amount.
    private static string Quote(string text, int start, int length)
    {
        var to = Math.Min(text.Length, start + length + 25);
        return text[start..to].Trim();
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(
        @"czynsz\w*\s+(?:administracyjn\w*|adm(?:in)?\.(?!\w)|adm\b|eksploatacyjn\w*|(?:do|dla)\s+(?:wspólnoty|spółdzielni(?:\s+mieszkaniowej)?|administracji|sm\b))"
        + @"|opłat\w*\s+(?:administracyjn\w*|eksploatacyjn\w*|czynszow\w*|(?:do|dla)\s+(?:wspólnoty|spółdzielni(?:\s+mieszkaniowej)?|administracji))"
        + @"|(?:\+|plus)\s*(?!czynsz\w*\s+najmu)czynsz\w*(?:\s+(?:administracyjn\w*|eksploatacyjn\w*))?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Label();

    // What may stand between the label and the amount: "wynosi", "wynoszą", "w wysokości", "w kwocie", "w cenie", a comma, "ok.", "miesięcznie", a short bracket.
    [GeneratedRegex(
        @"^[\s:=\-–—,]*(?:\([^)]{0,40}\)\s*)?(?:wynos\w*|w\s+wysokości|w\s+kwocie|w\s+cenie(?=\s*\d)|to|około|ok\.?|ca\.?|~|aktualnie|obecnie|miesięcznie|mies\.?|:|,|\s|-|–)*"
        + @"(?<whole>\d{1,3}(?:[ .]\d{3})+|\d+)(?:[,.](?<fraction>\d{1,2}))?\s*(?:zł|zl|pln|złotych|,-)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AmountAfter();

    // An amount right before the label, not that of the deposit or the price ("kaucja 3000 zł czynsz administracyjny…"),
    // nor the end of one written with a thousands space ("3 500").
    [GeneratedRegex(
        @"(?<!(?:kaucj\w*|depozyt\w*|cena|cen[aęy]\s+najmu|najmu|odstępne)\s*:?\s*)(?<![\d.,]\s?)(?<whole>\d{1,3}(?:[ .]\d{3})+|\d+)(?:[,.](?<fraction>\d{1,2}))?\s*(?<currency>zł|zl|pln|,-)?\s*(?:[+\-–•]\s*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AmountBefore();

    // A full stop or a dash starts a new item only before a capital letter: "700 zł - Zaliczka na prąd", not "1300 zł -
    // ryczałt z mediami" or "500 zł (zawiera m.in. zaliczki)".
    [GeneratedRegex(@"[;•]|\.(?=\s*\p{Lu})|\s[-–—]\s(?=\p{Lu})")]
    private static partial Regex ItemSeparator();

    // The text says the admin rent is in the price, or that there is none; never after "nie" ("cena nie obejmuje czynszu").
    [GeneratedRegex(
        @"(?<!\bnie\s+)(?:w\s+tym|zawiera\w*|obejmuj\w*|wliczon\w*|w\s+cen(?:ie|ę)(?:\s+najmu)?)(?:\s+(?:jest|są|już|również|także|zawart\w*|wliczon\w*))*\s*:?\s*(?:czynsz\s+najmu\s+(?:oraz|i)\s+)?czynsz\w*\s+(?:administracyjn\w*|adm\b|do\s+(?:spółdzielni|wspólnoty)|dla\s+(?:spółdzielni|wspólnoty))"
        + @"|bezczynszow\w*|bez\s+(?:dodatkowego\s+)?czynszu|brak\s+(?:dodatkowego\s+)?czynszu|nie\s+ma\s+(?:dodatkowego\s+|żadnego\s+)?czynszu"
        + @"|nie\s+ma\s+(?:dodatkowych\s+|żadnych\s+)?opłat\s+(?:typu\s+czynsz|za\s+zarządzanie|do\s+(?:wspólnoty|spółdzielni))"
        + @"|brak\s+(?:dodatkowych\s+)?opłat\s+(?:administracyjnych|do\s+(?:wspólnoty|spółdzielni))|(?<![\d.,]\s?)0\s*zł\s+(?:czynszu(?!\s+najmu)|opłaty\s+administracyjnej|do\s+wspólnoty)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoRent();

    [GeneratedRegex(@"^(?:\+|plus)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlusLabel();

    [GeneratedRegex(@"(?:\+|\bplus)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PlusBefore();

    [GeneratedRegex(
        @"\d\s*(?:zł|zl|pln|,-)\s*[-–—]\s*(?:czynsz\w*\s+najmu|najem|odstępne|wynajem)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AmountFirstList();

    // The amount and its dash right before the label, in a list of "amount - item".
    [GeneratedRegex(
        @"(?<![\d.,]\s?)(?<whole>\d{1,3}(?:[ .]\d{3})+|\d+)(?:[,.](?<fraction>\d{1,2}))?\s*(?:zł|zl|pln|,-)?\s*[-–—]\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ListedAmount();

    // Utilities joined to the label of an amount before it, so the amount holds them too: "1200 zł opłaty administracyjne
    // oraz zaliczka na prąd", "1 000 zł – opłaty administracyjne i media". Not with an amount of their own ("oraz zaliczka
    // na prąd (120 zł/os)") or billed by usage ("i prąd wg zużycia"); "z zaliczkami na media" are the building's advances.
    [GeneratedRegex(
        @"^\s*(?:oraz|i|wraz\s+z|razem\s+z)\s+(?:zaliczk\w*\s+(?:na|za)\s+(?:prąd|energi\w*|gaz\b|internet)|media|prąd|energi\w*\s+elektr|gaz\b|internet)"
        + @"(?!\s*\(?\s*\d|[^.;]{0,25}(?:wg|według|zużyci|licznik|osobno|dodatkowo|płatn))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UtilitiesAfterLabel();

    // The amount is the advance named right after it, not the rent before it: "300 zł czynsz administracyjny (w tym zaliczki
    // na wodę) 650 zł zaliczki na prąd i gaz". An advance with an amount of its own is the next item ("Czynsz
    // administracyjny: 698 zł Zaliczka na media: 200 zł").
    [GeneratedRegex(
        @"^\s*[-–—:]?\s*zaliczk\w*\s+(?:na\s+)?(?:prąd|gaz\b|energi|media|internet)(?![^\d;]{0,25}\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AdvanceNamedAfter();

    [GeneratedRegex(@"\b(?:w|we|roku|rok|od|do|z|po)\s*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DateWordBefore();

    // A space to park, not a garage the building has ("sprzątanie części wspólnych, w tym garażu").
    private const string ParkingSpace = @"(?:miejsc\w*\s+(?:postojow|parkingow)|parking\b|garaż(?:em)?\b|hal\w*\s+garaż)";

    // A parking space or a garage in the amount ("850 zł (z miejscem postojowym)", "czynsz administracyjny wraz z garażem:
    // 900 zł"): the admin rent alone is not known, and the space is often optional.
    [GeneratedRegex(BracketAfterAmount + @"[^)]*?" + ParkingSpace, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ParkingAfter();

    [GeneratedRegex(
        @"(?:\bz|wraz\s+z|w\s+tym|łącznie\s+z|razem\s+z|obejmuj\w*|zawiera\w*)\s+(?!możliw)(?:[\p{L}.]+\s+){0,2}?" + ParkingSpace,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WithParking();

    [GeneratedRegex(@"bezczynszow", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WithoutAdminRent();

    [GeneratedRegex(
        @"^[\s:\-–(]*(?:jest\s+)?(?:już\s+)?(?:w\s+cenie(?!\s*\d)|(?:wliczon|zawart|uwzględnion)\w*\s+w\s+(?:cen|czynsz)\w*|(?:wliczon|zawart|uwzględnion)\w*\s+w\s+cen\w*|po\s+stronie\s+właściciela|płaci\s+właściciel|opłaca\s+właściciel)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Included();

    [GeneratedRegex(
        @"^[^.;\n]{0,40}(?:/\s*os|(?:za|na|od)\s+(?:każd\w*\s+|jedn\w*\s+)?(?:os[oó]b\w*|os\b)|(?:za|od|na)\s+g[łl]ow\w*|każd\w*\s+os[oó]b\w*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PerPerson();

    // An amount per m² ("9,42 zł/mkw.") is a rate, not the rent.
    [GeneratedRegex(@"^\s*/\s*(?:m|mkw|m2|m²)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PerM2();

    // Utilities billed by usage named between the label and the amount: "opłaty eksploatacyjne (media + Wi-Fi): 500 zł";
    // "zaliczki na media" are the building's advances, part of the rent.
    [GeneratedRegex(@"(?<!zaliczk\w*\s+na\s+)media|prąd|energi\w*\s+elektr|gaz\b|internet|wi-?fi", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Utilities();

    // A bracket right after the amount, or after its period or "łącznie" ("870 PLN miesięcznie (", "310 zł/msc (",
    // "1 000 zł łącznie ("), says what the amount holds; one after other words ("400 zł oraz media (prąd, gaz)", "+ media (…)") is about something else.
    private const string BracketAfterAmount =
        @"^[\s.,]*(?:/\s*)?(?:(?:miesi\w*|mies\.?|msc\.?|mc\.?|m-c\.?|łącznie|razem|w\s+sumie|ogółem)[\s.,/]*){0,2}\(";

    // Utilities billed by usage in that bracket: "500 zł (+ prąd i internet)", "870 PLN miesięcznie (czynsz, prąd, internet)".
    [GeneratedRegex(BracketAfterAmount + @"[^)]*?(?:(?<!zaliczk\w*\s+na\s+)media|prąd|energi\w*\s+elektr|gaz\b|internet)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UtilitiesAfter();

    [GeneratedRegex(
        @"z\s+mediami|wraz\s+z\s+mediami|ze\s+wszystkim\b|zaliczk\w*\s+(?:(?:na|za)\s+)?wszystkie\s+media|ryczałt|w\s+tym\s+(?:media|prąd|gaz)|obejmuje\s+(?:media|prąd)|zawiera\s+(?:media|prąd)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WithUtilities();
}
