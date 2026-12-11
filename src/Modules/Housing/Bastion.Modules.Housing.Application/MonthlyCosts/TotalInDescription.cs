using System.Text.RegularExpressions;

namespace Bastion.Modules.Housing.Application.MonthlyCosts;

// The monthly totals an offer's text states: "Łącznie: 2 766 zł miesięcznie + prąd", "razem 4 850 zł", "Całkowity koszt:
// 1700 zł". A total holds what the seller counts in it (often utilities or a parking space), so it never replaces the
// monthly cost; it is shown next to it. Left out: the first amount of a sum ("Całkowity koszt to 2500 zł + 675 zł",
// "Łączne koszty najmu to 1750 zł czynsz dla właściciela; 600 zł zaliczka na media"), an item of a list after the word
// ("SUMA KOSZTÓW NAJMU: czynsz najmu: 8 000 PLN, czynsz administracyjny: 1 500 PLN"), one of two choices ("4 000 zł łącznie
// z miejscem w garażu lub 3 500 zł bez"), a sum due once ("Łączna kwota do wpłaty przy podpisaniu umowy: 7 900 zł") and a
// total per person.
public static partial class TotalInDescription
{
    public static IReadOnlyList<RentInDescription.Mention> Read(string? title, string? description)
    {
        var text = RentInDescription.Clean($"{title}. {description}");
        var totals = new List<RentInDescription.Mention>();
        foreach (Match total in Total().Matches(text))
        {
            var gap = total.Groups["gap"].Value;
            var after = text[(total.Index + total.Length)..];
            if (DueOnce().IsMatch(gap) || DueOnceAfter().IsMatch(after) || ItemOfList().IsMatch(gap)
                || FirstOfSum().IsMatch(after) || OwnersPart().IsMatch(after)
                || RentInDescription.PerPerson().IsMatch(gap) || RentInDescription.PerPerson().IsMatch(after))
            {
                continue;
            }

            // A longer quote than the rent's: what follows a total says what it holds ("ok. 3170 zł dla 1 osoby lub 3280 zł dla
            // 2 osób + zużycie prądu").
            var quote = RentInDescription.Quote(text, total.Index, total.Length + QuoteAfterAmount);
            totals.Add(new RentInDescription.Mention(RentInDescription.ReadAmount(total), quote));
        }

        return totals;
    }

    private const int QuoteAfterAmount = 50;

    // A word of a total, then within a few words (no other number, no end of a sentence; "ok." is fine) the amount.
    [GeneratedRegex(
        @"\b(?:łącznie|razem|w\s+sumie|ogółem|całość|suma|(?:całkowit|łączn)\w*\s+(?:miesięczn\w*\s+)?(?:koszt|kwot|opłat)\w*|koszt\w*\s+(?:całkowit|łączn)\w*)"
        + @"(?<gap>(?:ok\.|[^.;\d]){0,40}?)"
        + @"(?<![\d.,]|\d\s)(?<whole>\d{1,3}(?:[ .]\d{3})+|\d+)(?:[,.](?<fraction>\d{1,2}))?\s*(?:zł|zl|pln|złotych|,-)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Total();

    // A sum paid once, not a month: the deposit, the payment at the start, the notary, the commission. Not a word that may
    // name the monthly payments too ("Łączna kwota wpłat miesięcznych", "od pierwszego miesiąca").
    [GeneratedRegex(
        @"kaucj|depozyt|do\s+wpłaty|wpłat\w*\s+(?:na\s+start|przy|początkow)|podpisani|początkow|pierwsz\w*\s+(?:wpłat|płatnoś)|notari|prowizj|wynagrodzeni|jednoraz",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DueOnce();

    [GeneratedRegex(
        @"^\s*(?:do\s+wpłaty|przy\s+podpisaniu|na\s+start|jednorazow)|^[^.;\d]{0,60}za\s+pierwszy\s+miesiąc",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DueOnceAfter();

    // Between the word and the amount: a list's dash or bullet before an item's name ("Całkowity koszt wynajmu: - najem
    // 1950 zł"; "Łącznie – ok. 3 180 zł" is the total), a label of its own after a colon ("SUMA KOSZTÓW: czynsz najmu:
    // 8 000 PLN"), or a choice ("łącznie z miejscem w garażu lub 3 500 zł").
    [GeneratedRegex(
        @"\s[-–—•]\s+(?!ok\b|około\b|ca\b)\p{L}|:[^:]*:|\b(?:lub|albo)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ItemOfList();

    // The amount is the owner's part: "1750 zł czynsz dla właściciela", "2600 zł (odstępne dla właściciela)".
    [GeneratedRegex(
        @"^[\s(\-–]*(?:czynsz\w*\s+(?:miesięczn\w*\s+)?(?:dla|do)\s+właściciel|odstępne|dla\s+(?:wynajmującego|właściciela))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OwnersPart();

    // The amount is the first of a sum, a number or the admin rent added to it: "2500 zł (czynsz najmu) + 675 zł",
    // "5000 zł + ok. czynsz (1260 zł)", "2500 zł/ miesiąc. Do tego 500 zł", "2500 zł, dodatkowo płatny czynsz 1200 zł"
    // ("dodatkowo" only before the rent: "Miejsce w garażu dodatkowo płatne 100 zł" is an option, and so is an amount the
    // text calls optional: "Łącznie 3 300 zł + 300 zł za garaż (opcjonalnie)"). Utilities by usage after a "+" leave the
    // total as it is ("Łącznie: 2 150 zł miesięcznie + opłaty za energię").
    [GeneratedRegex(
        @"^[^;\d+]{0,40}?(?:(?:\+|\bplus\b|\bdo\s+tego\b)\s*(?:(?:ok\.?|około|miesięczn\w*)\s*)*\d(?![^.;+]{0,50}(?:opcjonaln|na\s+życzenie|w\s+opcji))|(?:\+|\bplus\b|\bdo\s+tego\b|\bdodatkowo\b)\s*(?:(?:płatn\w*|ok\.?|około|miesięczn\w*|:)\s*)*"
        + @"(?:czynsz|opłat\w*\s+(?:administracyjn|eksploatacyjn|czynszow|(?:do|dla)\s+(?:wspólnot|spółdzielni|administracji)|na\s+rzecz)))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirstOfSum();
}
