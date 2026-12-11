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
    // Quote: the words around the amount, as the text writes them, so the user can check it. FollowsLabel: the amount stands
    // right after a label of its own ("opłata na rzecz spółdzielni 1530 zł"), not before one, where it may end the previous
    // item, nor after a label joined to the price ("z czynszem administracyjnym: 4 400 zł", "najem i opłata administracyjna
    // wynoszą 2 049 zł"), where it is the total, nor before "kaucja" ("czynsz administracyjny 2000 zł – kaucja zwrotna"), where
    // it may be the deposit.
    public sealed record Mention(decimal Amount, string Quote, bool FollowsLabel = false);

    // Amounts: every admin rent the text states, in its order; AmountsWithUtilities: every amount the text gives for the admin
    // rent together with utilities ("opłaty administracyjne i media 1 600 zł", "900 zł czynsz z mediami"), which the monthly
    // cost takes only when nothing else gives the rent; Included: the text says the rent is in the price or there is none.
    public sealed record Reading(
        IReadOnlyList<Mention> Amounts, IReadOnlyList<Mention> AmountsWithUtilities, bool Included, string? IncludedQuote);

    private const int LookAhead = 140;

    public static Reading Read(string? title, string? description)
    {
        var text = Clean($"{title}. {description}");
        // A list of "amount - item" ("2700 PLN - czynsz najmu 600 PLN - czynsz administracyjny 100 PLN - zaliczka na prąd"):
        // the amount of an item stands before its label, and the one after the label is the next item's.
        var isAmountFirstList = AmountFirstList().IsMatch(text);
        var amounts = new List<Mention>();
        var amountsWithUtilities = new List<Mention>();
        string? includedQuote = null;
        foreach (Match label in Label().Matches(text))
        {
            var rest = text.Substring(label.Index + label.Length, Math.Min(LookAhead, text.Length - label.Index - label.Length));
            if (Included().Match(rest) is { Success: true } included)
            {
                includedQuote ??= Quote(text, label.Index, label.Length + included.Length);
                continue;
            }

            var start = Math.Max(0, label.Index - 40);
            if (isAmountFirstList && ListedAmount().Match(text[start..label.Index]) is { Success: true } listed)
            {
                // The item runs up to the next amount: "czynsz administracyjny (w tym zaliczki na wszystkie media) 1 000 PLN".
                var digit = rest.AsSpan().IndexOfAnyInRange('0', '9');
                var listedItem = digit < 0 ? rest : rest[..digit];
                if (!PerPerson().IsMatch(listedItem) && !WithParking().IsMatch(listedItem) && ReadAmount(listed) is var listedAmount and > 0)
                {
                    var listedStart = start + listed.Index;
                    var mention = new Mention(listedAmount, Quote(text, listedStart, label.Index + label.Length - listedStart));
                    var holdsUtilities = WithUtilities().IsMatch(label.Value + listedItem) || UtilitiesAfterLabel().IsMatch(listedItem);
                    (holdsUtilities ? amountsWithUtilities : amounts).Add(mention);
                }

                continue;
            }

            // The words after the amount up to the end of its item ("…700 zł - Zaliczka na prąd" is the next item, not the
            // rent's). An advance named right after the amount makes it the next item's ("1600 PLN opłaty dla Wspólnoty
            // Mieszkaniowej 250 PLN zaliczka na prąd"): the rent's amount is then the one before the label. After a colon the
            // amount is the label's ("Czynsz administracyjny: 1000 zł zaliczka media"); a colon inside a bracket ("(w tym:
            // woda)") is not the label's.
            var after = AmountAfter().Match(rest);
            var gap = after.Success ? rest[..after.Groups["whole"].Index] : "";
            var afterAmount = after.Success ? rest[(after.Index + after.Length)..] : "";
            var tail = afterAmount[..FindItemEnd(afterAmount)];
            var bracket = gap.IndexOf('(');
            var hasColon = (bracket < 0 ? gap : gap[..bracket]).Contains(':');
            var isNextItemsAdvance = after.Success && AdvanceNamedAfter().IsMatch(tail) && !hasColon;
            if (after.Success && !isNextItemsAdvance)
            {
                if (PerPerson().IsMatch(gap) || PerPerson().IsMatch(tail) || PerM2().IsMatch(tail)
                    || ParkingAfter().IsMatch(tail) || WithParking().IsMatch(gap + tail))
                {
                    continue;
                }

                var value = ReadAmount(after);
                var followsLabel = !JoinedToPrice().IsMatch(label.Value) && !JoinedBefore().IsMatch(text[start..label.Index])
                    && !DepositAfter().IsMatch(afterAmount);
                var mention = new Mention(value, Quote(text, label.Index, label.Length + after.Index + after.Length), followsLabel);
                if (Utilities().IsMatch(gap) || UtilitiesAfter().IsMatch(tail) || UtilitiesNamedAfter().IsMatch(tail)
                    || WithUtilities().IsMatch(label.Value + gap + tail))
                {
                    if (value > 0)
                    {
                        amountsWithUtilities.Add(mention);
                    }
                }
                else if (value == 0)
                {
                    includedQuote ??= mention.Quote;
                }
                else
                {
                    amounts.Add(mention);
                }

                continue;
            }

            // "950 zł czynsz do wspólnoty", "+ 750 czynsz administracyjny", "900 zł zaliczka na czynsz do administracji": the
            // amount right before the label. Before "+ czynsz" or "+ opłaty eksploatacyjne" it is the price ("1150 zł + opłata
            // eksploatacyjna"); a year after "w" or "roku" is a date ("odmalowane w 2024 Czynsz dla spółdzielni…"). After an
            // advance named after the label the text lists "amount item", so the amount before is the label's even right after
            // "czynsz najmu" ("2000 PLN czynsz najmu 850 PLN czynsz administracyjny 150 PLN zaliczka na prąd").
            var labelItem = rest[..FindItemEnd(rest)];
            var textBefore = text[start..label.Index];
            var before = AdvanceBefore().Match(textBefore);
            if (!before.Success && isNextItemsAdvance)
            {
                before = AmountOfItemBefore().Match(textBefore);
            }

            if (!before.Success)
            {
                before = AmountBefore().Match(textBefore);
            }

            if (!IsAddedToPrice(text, label)
                && !WithParking().IsMatch(labelItem)
                && before.Success
                && ReadAmount(before) is var amountBefore and > 0
                && !IsYear(text[start..(start + before.Index)], before, amountBefore))
            {
                var mention = new Mention(amountBefore, Quote(text, start + before.Index, label.Index + label.Length - start - before.Index));
                var holdsUtilities = WithUtilities().IsMatch(label.Value + labelItem) || UtilitiesAfterLabel().IsMatch(labelItem);
                (holdsUtilities ? amountsWithUtilities : amounts).Add(mention);
            }
        }

        if (includedQuote is null && NoRent().Match(text) is { Success: true } noRent)
        {
            includedQuote = Quote(text, noRent.Index, noRent.Length);
        }

        return new Reading(amounts, amountsWithUtilities, includedQuote is not null, includedQuote);
    }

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
    internal static string Clean(string text)
    {
        var plain = WebUtility.HtmlDecode(Tags().Replace(text, " ")).Replace('\u00a0', ' ');
        return Spaces().Replace(plain, " ").Trim();
    }

    // "1 500", "1.500" and "1500" are thousands; ",08" or ".5" are grosze.
    internal static decimal ReadAmount(Match amount)
    {
        var whole = decimal.Parse(amount.Groups["whole"].Value.Replace(" ", "").Replace(".", ""), CultureInfo.InvariantCulture);
        var fraction = amount.Groups["fraction"].Value;
        return fraction.Length == 0 ? whole : whole + decimal.Parse(fraction.PadRight(2, '0'), CultureInfo.InvariantCulture) / 100;
    }

    // From the label on, with a few words after the amount.
    internal static string Quote(string text, int start, int length)
    {
        var to = Math.Min(text.Length, start + length + 25);
        return text[start..to].Trim();
    }

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // "czynsz z mediami" is the admin rent with utilities ("1300 zł + 900 zł czynsz z mediami"); "+ opłaty" or "+ zaliczki"
    // right before an amount is what comes on top of the price ("Czynsz: 3100 PLN + zaliczki: 912 PLN").
    [GeneratedRegex(
        @"czynsz\w*\s+(?:administracyjn\w*|adm(?:in)?\.(?!\w)|adm\b|eksploatacyjn\w*|(?:do|dla)\s+(?:wspólnoty|spółdzielni(?:\s+mieszkaniowej)?|administracji|sm\b)|(?:wraz\s+)?z\s+mediami)"
        + @"|opłat\w*\s+(?:administracyjn\w*|eksploatacyjn\w*|czynszow\w*|(?:do|dla)\s+(?:wspólnoty|spółdzielni(?:\s+mieszkaniowej)?|administracji)|na\s+rzecz\s+(?:wspólnoty|spółdzielni)(?:\s+mieszkaniowej)?)"
        + @"|(?:\+|plus)\s*(?!czynsz\w*\s+najmu)czynsz\w*(?:\s+(?:administracyjn\w*|eksploatacyjn\w*))?"
        + @"|(?:\+|plus)\s*(?:opłat\w*|zaliczk\w*)(?=\s*:?\s*\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Label();

    // A label in the instrumental case is joined to the price: "razem z czynszem administracyjnym", "wraz z opłatami". A bare
    // "czynsz z mediami" may be the whole rent with utilities ("Cena 1300 zł, czynsz z mediami 2200 zł").
    [GeneratedRegex(@"^(?:czynszem|opłat(?:ami|ą))\b|^czynsz\s+(?:wraz\s+)?z\s+mediami", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JoinedToPrice();

    // The label is the second of two items the amount after it sums: "najem i wskazana opłata administracyjna wynoszą".
    [GeneratedRegex(@"\b(?:najem|najmu|czynsz\w*|cen\w*|odstępne)\s+(?:i|oraz)\s+(?:\p{L}+\s+)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex JoinedBefore();

    // An amount with its currency right before the label, in a list of "amount item" without dashes; not the amount of a
    // label before it ("Kaucja: 2000 zł", "Cena 4000 zł"), as "czynsz najmu" is ("2000 PLN czynsz najmu 850 PLN").
    [GeneratedRegex(
        @"(?<!(?:kaucj\w*|depozyt\w*|cen\w*|:)\s*)(?<![\d.,]\s?)(?<whole>\d{1,3}(?:[ .]\d{3})+|\d+)(?:[,.](?<fraction>\d{1,2}))?\s*(?<currency>zł|zl|pln)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AmountOfItemBefore();

    // The amount of an advance right before the label: "900 zł zaliczka na czynsz do administracji".
    [GeneratedRegex(
        @"(?<![\d.,]\s?)(?<whole>\d{1,3}(?:[ .]\d{3})+|\d+)(?:[,.](?<fraction>\d{1,2}))?\s*(?:zł|zl|pln|,-)?\s*(?:[-–—]\s*)?zaliczk\w*\s+(?:na|za)\s+$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AdvanceBefore();

    // What may stand between the label and the amount: "wynosi", "wynoszą", "w wysokości", "w kwocie", "w cenie", a comma, "ok.",
    // "miesięcznie", a short bracket, utilities joined to the label ("opłaty administracyjne i media 1600 zł").
    [GeneratedRegex(
        @"^[\s:=\-–—,]*(?:(?:i|oraz|wraz\s+z|z)\s+(?:media|mediami)\b)?[\s:=\-–—,]*(?:\([^)]{0,40}\)\s*)?(?:wynos\w*|w\s+wysokości|w\s+kwocie|w\s+cenie(?=\s*\d)|to|około|ok\.?|ca\.?|~|aktualnie|obecnie|miesięcznie|mies\.?|:|,|\s|-|–)*"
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
    // A bare "czynsz" in or with the price is the admin rent too ("Czynsz w cenie", "1650 zł, w cenie czynsz"), unless an
    // amount follows ("piwnica w cenie Czynsz: ok 800 zł") or it is the owner's ("cena obejmuje czynsz właściciela").
    [GeneratedRegex(
        @"\bczynsz\s+(?:(?:jest|już)\s+)*(?:w\s+cenie|(?:wliczon|zawart|uwzględnion)\w*\s+w\s+cen\w*)(?!\s*(?:najmu\s*)?:?\s*\d)"
        + @"|(?<!\bnie\s+)(?:cen\w*\s+(?:zawiera|obejmuje)|w\s+cenie(?:\s+najmu)?(?:\s+jest)?)\s+(?:już\s+)?czynsz\b(?!\s*(?:najmu|właściciel\w*|dla\s+właściciel\w*|:|\d))"
        + @"|(?<!\bnie\s+)(?:w\s+tym|zawiera\w*|obejmuj\w*|wliczon\w*|w\s+cen(?:ie|ę)(?:\s+najmu)?)(?:\s+(?:jest|są|już|również|także|zawart\w*|wliczon\w*))*\s*:?\s*(?:czynsz\s+najmu\s+(?:oraz|i)\s+)?czynsz\w*\s+(?:administracyjn\w*|adm\b|do\s+(?:spółdzielni|wspólnoty)|dla\s+(?:spółdzielni|wspólnoty))"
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
    // oraz zaliczka na prąd", "1 000 zł – opłaty administracyjne i media", "1.500 zł - zaliczka na czynsz administracyjny,
    // prąd, Internet". Not with an amount of their own ("oraz zaliczka
    // na prąd (120 zł/os)") or billed by usage ("i prąd wg zużycia"); "z zaliczkami na media" are the building's advances.
    [GeneratedRegex(
        @"^\s*(?:(?:oraz|i|wraz\s+z|razem\s+z)\s+(?:zaliczk\w*\s+(?:na|za)\s+(?:prąd|energi\w*|gaz\b|internet)|media|prąd|energi\w*\s+elektr|gaz\b|internet)"
        + @"|,(?:(?!wg|według|zużyci|licznik|osobno|dodatkowo|płatn)[\p{L}.,\s]){0,40}?(?<!\p{L})(?<!zaliczk\w*\s+(?:na|za)\s+)(?:media|prąd|energi\w*\s+elektr|gaz|internet)\b)"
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

    [GeneratedRegex(
        @"^[\s:\-–(]*(?:jest\s+)?(?:już\s+)?(?:w\s+cenie(?!\s*\d)|(?:wliczon|zawart|uwzględnion)\w*\s+w\s+(?:cen|czynsz)\w*|(?:wliczon|zawart|uwzględnion)\w*\s+w\s+cen\w*|po\s+stronie\s+właściciela|płaci\s+właściciel|opłaca\s+właściciel)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Included();

    [GeneratedRegex(
        @"^[^.;\n]{0,40}(?:/\s*os|(?:za|na|od)\s+(?:każd\w*\s+|jedn\w*\s+)?(?:os[oó]b\w*|os\b)|(?:za|od|na)\s+g[łl]ow\w*|każd\w*\s+os[oó]b\w*)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    internal static partial Regex PerPerson();

    // "Kaucja" without an amount of its own right after the amount: the amount may be the deposit's, in a list of "amount -
    // item" ("czynsz administracyjny 2000 zł – kaucja zwrotna", "+ czynsz 4 000zł kaucja"), or the rent's ("opłaty
    // administracyjne ok 750 zł - kaucja jednomiesięczna").
    [GeneratedRegex(@"^\s*[-–—]?\s*(?:kaucj|depozyt)\w*(?![^.;\d]{0,25}\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DepositAfter();

    // Utilities the amount pays for, named right after it: "+ opłaty 200 zł za prąd i internet".
    [GeneratedRegex(@"^\s*(?:za|na)\s+(?:prąd|energi\w*|gaz\b|internet|media|wi-?fi)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UtilitiesNamedAfter();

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
