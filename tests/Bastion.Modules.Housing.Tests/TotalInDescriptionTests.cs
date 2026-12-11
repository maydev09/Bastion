using Bastion.Modules.Housing.Application.MonthlyCosts;

namespace Bastion.Modules.Housing.Tests;

// The texts follow real OtoDom descriptions, shortened and without personal data.
public class TotalInDescriptionTests
{
    [TestCase("Odstępne: 1700 zł miesięcznie Czynsz administracyjny: 450 zł miesięcznie Łącznie: 2150 zł miesięcznie + opłaty za energię według zużycia", 2150)]
    [TestCase("Czynsz najmu: 5 232 PLN/miesięcznie Opłata eksploatacyjna: 693 PLN/miesięcznie Razem : 5 925 PLN/miesięcznie", 5925)]
    [TestCase("• najem: 2690 zł, • media/opłaty administracyjne: 610 zł, • razem: 3300 zł • dodatkowo: prąd według zużycia.", 3300)]
    [TestCase("Czynsz najmu: 3 000 zł Opłaty miesięczne: 1 000 zł Łączny koszt: 4 000 zł miesięcznie Kaucja: 4 000 zł", 4000)]
    [TestCase("ŁĄCZNY KOSZT: około 5 600 zł/mies. (4 500 zł najmu + około 1 100 zł czynszu)", 5600)]
    [TestCase("Czynsz 2.800 zł plus 1.200 zł opłaty administracyjne i zaliczki na media, razem 4.000 zł/m-c plus prąd według zużycia.", 4000)]
    [TestCase("Całość opłat : 3300 zł/mc Depozyt zabezpieczający jest płatny jednorazowo.", 3300)]
    [TestCase("Cena najmu: 2100 zł + czynsz 500 zł. Łącznie ok. 2600 zł miesięcznie.", 2600)]
    [TestCase("Całkowity koszt wynajmu to 1550 zł miesięcznie + opłaty licznikowe.", 1550)]
    [TestCase("Łącznie miesięcznie: 3200 zł (dla 1 osoby, przy umowie min. 9–12 miesięcy)", 3200)]
    [TestCase("Opłaty: Czynsz 4000 zł Zaliczki na media woda ogrzewanie śmiecie 350 zł Łącznie 4350 zł plus prąd Kaucja 4000 zł", 4350)]
    [TestCase("Opłata za najem + czynsz administracji to łącznie 3100 zł. W tym jest centralne ogrzewanie.", 3100)]
    [TestCase("mieszkanie: opłata miesięczna 3500 zł + czynsz 1000 zł (razem 4500 zł/miesiąc) - dodatkowo płatny prąd", 4500)]
    [TestCase("Czynsz najmu – 2 900 zł miesięcznie Zaliczka na opłaty – 1 000 zł miesięcznie Łącznie – 3 900 zł miesięcznie", 3900)]
    [TestCase("120 zł – zaliczka na gaz Łączna wysokość zaliczek dla dwóch osób: 1100 zł Łączny miesięczny koszt dla dwóch osób: 3070 zł", 3070)]
    [TestCase("Prąd – ok. 80 zł miesięcznie. Łączny koszt miesięczny – ok. 1 930 zł. Kaucja zwrotna – 3 000 zł.", 1930)]
    [TestCase("Łączna suma opłat miesięcznych wynosi 3550 zł. Miejsce w garażu podziemnym dodatkowo płatne 100 zł.", 3550)]
    [TestCase("Łącznie 3 300 zł miesięcznie + 300 zł za miejsce w garażu (opcjonalnie).", 3300)]
    [TestCase("Łączna kwota wpłat miesięcznych: 3 000 zł, płatna do 10. dnia miesiąca.", 3000)]
    public void Reads_the_monthly_total(string description, decimal amount)
    {
        var totals = TotalInDescription.Read(null, description);

        Assert.That(totals.Select(t => t.Amount), Is.EqualTo(new[] { amount }));
    }

    // The first amount of a sum, a sum due once and a total per person are no monthly total.
    [TestCase("Całkowity koszt wynajmu to 2500 zł (czynsz najmu) + 675 zł (opłata administracyjna).")]
    [TestCase("Całkowity koszt to 2300 zł czynsz do właściciela plus 396 zł czynsz do wspólnoty.")]
    [TestCase("Łączny koszt wynajmu wynosi 2500,00 zł dla Wynajmującego, plus miesięczne opłaty do Wspólnoty Mieszkaniowej.")]
    [TestCase("Łączny koszt wynajmu z garażem 4500 zł + czynsz administracyjny około 1200 zł.")]
    [TestCase("Kaucja zwrotna: 4 000 zł. Łączna kwota do wpłaty przy rozpoczęciu najmu: 6 400 zł.")]
    [TestCase("Łączne koszty początkowe: 7.060 zł.")]
    [TestCase("ŁĄCZNIE: 4100 ZŁ + OPŁATY ZA MEDIA I EKSPLOATACJĘ ZA PIERWSZY MIESIĄC.")]
    [TestCase("Dwa miejsca postojowe: 200 zł miesięcznie łącznie Kaucja: 2 700 zł")]
    [TestCase("Całkowity koszt najmu 5000 zł + ok. czynsz (1260 zł) + opłata za zużycie prądu (ok. 180 zł)")]
    [TestCase("Całkowity koszt miesięczny to 2500 zł, dodatkowo płatny czynsz 1200 zł (zawiera zaliczki na wodę).")]
    [TestCase("Całkowity koszt najmu: 2500 zł/ miesiąc. Do tego 500 zł na czynsz administracyjny i media.")]
    [TestCase("Łączne koszty najmu to 1750 zł czynsz dla właściciela; 600 zł zaliczka na media")]
    [TestCase("Łączne koszty najmu: - 2500 zł czynsz dla właściciela - 500 zł czynsz do administracji")]
    [TestCase("SUMA KOSZTÓW NAJMU: czynsz najmu: 8 000 PLN, czynsz administracyjny: 1 500 PLN")]
    [TestCase("Cena: 4 000 zł / miesiąc łącznie z miejscem w hali garażowej lub 3 500 zł / miesiąc bez miejsca.")]
    [TestCase("Łącznie 1200 zł za osobę, media wliczone.")]
    [TestCase("Łazienka razem z WC. Czynsz 2000 zł.")]
    public void Leaves_out_what_is_no_monthly_total(string description)
    {
        Assert.That(TotalInDescription.Read(null, description), Is.Empty);
    }

    [Test]
    public void Keeps_the_words_of_the_total()
    {
        var totals = TotalInDescription.Read(null, "<p>Najem 2 300 zł, opłaty 466 zł.</p><p>Łącznie: 2 766 zł miesięcznie + prąd</p>");

        Assert.That(totals.Single().Quote, Does.StartWith("Łącznie: 2 766 zł"));
    }
}
