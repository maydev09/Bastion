using Bastion.Modules.Housing.Application.MonthlyCosts;

namespace Bastion.Modules.Housing.Tests;

// The texts follow real OtoDom descriptions, shortened and without personal data.
public class RentInDescriptionTests
{
    [TestCase("<p>Czynsz administracyjny: 544,08 zł miesięcznie.</p>", 544.08)]
    [TestCase("Cena 2500 zł + czynsz 900 zł + media wg zużycia.", 900)]
    [TestCase("czynsz najmu 2500 zł + czynsz administracyjny: 544,08 zł", 544.08)]
    [TestCase("Opłaty 2200 zł czynsz najmu + 750 czynsz administracyjny + energia", 750)]
    [TestCase("Cena najmu: - 3700 zł czynsz najmu, - 950 zł czynsz do wspólnoty, - prąd według zużycia", 950)]
    [TestCase("Stosunkowo niskie opłaty eksploatacyjne, około 750 zł miesięcznie.", 750)]
    [TestCase("Czynsz dla Spółdzielni Mieszkaniowej - około 600 zł", 600)]
    [TestCase("Dodatkowe opłaty to czynsz adm. 1000 zł i prąd wg licznika.", 1000)]
    [TestCase("- Czynsz najmu 3300 zł - Czynsz administracyjny 700 zł - Zaliczka na prąd 150 zł", 700)]
    [TestCase("Opłaty: czynsz najmu - 2000 zł, czynsz administracyjny - 650 zł, kaucja - 2000 zł", 650)]
    [TestCase("Czynsz najmu 2200 zł + 899,54 zł czynsz administracyjny oraz zaliczka na media (120 zł/os). Kaucja: 3500 zł", 899.54)]
    [TestCase("Opłaty: 950 zł czynsz do wspólnoty i prąd wg zużycia.", 950)]
    [TestCase("Czynsz administracyjny: 698 zł Zaliczka na media: 200 zł Kaucja: 3000 zł", 698)]
    [TestCase("opłaty administracyjne 750zł zaliczka prąd - 150 (płatne co miesiąc)", 750)]
    [TestCase("Czynsz administracyjny (stały przez cały rok) ok.560 zł Zaliczka na prąd/gaz ok.200 zł", 560)]
    [TestCase("czynsz administracyjny: 579 zł( ze wszystkimi zaliczkami na wodę i ogrzewanie)", 579)]
    [TestCase("CENA 4 300 zł – czynsz najmu 1 700 zł – czynsz administracyjny z zaliczkami na media 4 300 zł – kaucja", 1700)]
    [TestCase("Czynsz administracyjny w cenie 2000 PLN. Układ funkcjonalny.", 2000)]
    [TestCase("Opłaty eksploatacyjne wynoszą ok. 1 070 zł.", 1070)]
    [TestCase("Opłata eksploatacyjna wynosi 870 zł.", 870)]
    [TestCase("Czynsz do wspólnoty w wysokości 1.250 zł", 1250)]
    [TestCase("czynsz dla spółdzielni (aktualnie) 480 PLN", 480)]
    [TestCase("Czynsz&nbsp;administracyjny&nbsp;– 600,- płatny do 10. dnia", 600)]
    [TestCase("Opłaty: Czynsz najmu - 2400 zł Opłata na rzecz wspólnoty - 670 zł (zawiera zaliczki na ogrzewanie)", 670)]
    [TestCase("Kwota najmu odstępne 1500zł + opłata na rzecz spółdzielni 1530 zł w tym zaliczka na centralne ogrzewanie", 1530)]
    [TestCase("Czynsz: 3100 PLN + zaliczki: 912 PLN Warunki najmu: Umowa na 12 miesięcy", 912)]
    [TestCase("Wynajem 2500 zł + opłaty 800 zł, łącznie 3300 zł, zawsze stała jedna kwota.", 800)]
    [TestCase("Koszty: czynsz najmu: 4400 zł miejsce parkingowe: 250 zł czynsz administracyjny: 1100 zł zaliczka media (prąd): wg. zużycia", 1100)]
    public void Reads_the_amount_after_a_label_of_the_admin_rent(string description, decimal amount)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That(reading.Amounts.Select(m => m.Amount), Is.EqualTo(new[] { amount }));
    }

    // In a list of "amount - item" the rent's amount stands before its label.
    [TestCase("OPŁATY: 2700 PLN - czynsz najmu dla właściciela 600 PLN - czynsz administracyjny 100 PLN - zaliczka na zużycie energii elektrycznej 3500 PLN - kaucja", 600)]
    [TestCase("KOSZT 2.500,00 zł - czynsz najmu dla właściciela 160,00 zł - czynsz administracyjny 540,00 zł - zaliczka na media (prąd, woda) 4.000,00 zł - kaucja", 160)]
    [TestCase("Opłaty 2 700 PLN – czynsz najmu 900 PLN – czynsz administracyjny 3 600 PLN – kaucja zwrotna", 900)]
    [TestCase("Opłaty 2 700 PLN – czynsz najmu 900 PLN – opłaty administracyjne (w tym zaliczki na wodę) 3 600 PLN – kaucja", 900)]
    [TestCase("Opłaty miesięczne 1700 zł czynsz najmu 900 zł zaliczka na czynsz do administracji koszty mediów", 900)]
    [TestCase("Opłaty: 3000 zł + 750 zł zaliczka na czynsz administracyjny + prąd", 750)]
    [TestCase("KOSZTY: 2000 PLN czynsz najmu 850 PLN czynsz administracyjny 150 PLN zaliczka na prąd Zainteresowany?", 850)]
    [TestCase("KOSZTY: 2000 PLN czynsz najmu 850 PLN czynsz administracyjny (w tym: woda, c.o.) 150 PLN zaliczka na prąd Zapraszamy", 850)]
    public void Reads_the_amount_before_the_label_in_a_list_of_amounts_first(string description, decimal amount)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That(reading.Amounts.Select(m => m.Amount), Is.EqualTo(new[] { amount }));
    }

    [TestCase("Kaucja 3000 zł czynsz administracyjny według zużycia")]
    [TestCase("Kaucja: 3 500 zł czynsz administracyjny według zużycia")]
    [TestCase("Mieszkanie za 1150 zł + opłata eksploatacyjna i media wg zużycia.")]
    [TestCase("Kawalerka 2500 zł + czynsz według rozliczenia wspólnoty.")]
    [TestCase("2 200 zł plus opłaty administracyjne")]
    [TestCase("Mieszkanie zostało odmalowane w 2024 Czynsz dla spółdzielni zawiera zaliczki na ogrzewanie.")]
    [TestCase("Wolne od 2026 Czynsz administracyjny według rozliczenia.")]
    [TestCase("Kaucja: 2000 zł Czynsz administracyjny 600 zł zaliczka na prąd wg zużycia")]
    public void The_deposit_the_price_or_a_year_before_the_label_is_no_rent(string description)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That(reading.Amounts, Is.Empty);
    }

    [Test]
    public void The_rent_of_the_lease_is_the_price_not_the_admin_rent()
    {
        var reading = RentInDescription.Read(null, "Czynsz najmu: 2 800 zł. Kaucja 3000 zł.");

        Assert.That((reading.Amounts, reading.Included), Is.EqualTo((Array.Empty<RentInDescription.Mention>(), false)));
    }

    [TestCase("Czynsz administracyjny wliczony w cenę.")]
    [TestCase("czynsz administracyjny w cenie najmu, media osobno")]
    [TestCase("Opłaty administracyjne po stronie właściciela.")]
    [TestCase("2800 PLN/mc (czynsz administracyjny wliczony w cenę najmu)")]
    [TestCase("Czynsz administracyjny zawarty w cenie.")]
    [TestCase("Cena najmu: 3000 zł (w tym wliczony jest już czynsz administracyjny) + media.")]
    [TestCase("Cena obejmuje czynsz najmu oraz czynsz administracyjny do spółdzielni.")]
    [TestCase("W cenie najmu zawarte są: czynsz administracyjny oraz miejsce postojowe.")]
    [TestCase("Czynsz administracyjny: jest już wliczony w czynsz najmu.")]
    [TestCase("czynsz najmu: 1 750 zł, czynsz administracyjny: 0 zł, media wg zużycia")]
    [TestCase("Nowe, bezczynszowe mieszkanie z ogródkiem.")]
    [TestCase("Brak dodatkowego czynszu administracyjnego.")]
    [TestCase("Nie ma czynszu do spółdzielni ani wspólnoty.")]
    [TestCase("Czynsz w cenie | 3 pokoje | 71m2 | Metro M2")]
    [TestCase("Kawalerka w Śródmieściu (czynsz wliczony w cenę).")]
    [TestCase("Najem 4200zł (czynsz już w cenie) + dodatkowo opłaty za prąd, gaz, wodę.")]
    [TestCase("Wynajmę mieszkanie na 6 piętrze. 1650zl w cenie czynsz. Dodatkowo woda wg zużycia.")]
    [TestCase("Cena zawiera czynsz i Internet. Dodatkowo: opłaty według zużycia ciepła.")]
    public void Reads_that_the_admin_rent_is_included_or_there_is_none(string description)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That((reading.Amounts.Count, reading.Included), Is.EqualTo((0, true)));
        Assert.That(reading.IncludedQuote, Is.Not.Empty);
    }

    // The building's advances for heating, water and waste are part of the rent; an amount for a number of tenants is what
    // the flat pays with them.
    [TestCase("Czynsz administracyjny 550 zł (2 os.), w tym śmieci.", 550)]
    [TestCase("Opłaty administracyjne: 780 zł (1-2os.)", 780)]
    [TestCase("Opłaty administracyjne: 560 zł/1 osoba; 700 zł/2 osoby;", 560)]
    [TestCase("Czynsz administracyjny: ok. 849 zł (w przypadku 1 osoby) lub 920 zł (2 osoby).", 849)]
    [TestCase("Opłaty administracyjne ok. 380zł przy jednej osobie + prąd.", 380)]
    [TestCase("Czynsz administracyjny 900 zł, w tym zaliczka na ogrzewanie i wodę.", 900)]
    [TestCase("Czynsz administracyjny: ok. 500 zł/miesiąc (zawiera m.in. zaliczki na wodę).", 500)]
    [TestCase("Czynsz do spółdzielni wynosi 870zł (woda, c.o., śmieci, winda).", 870)]
    [TestCase("Opłaty eksploatacyjne (zaliczki na media, fundusz remontowy): 640 zł", 640)]
    [TestCase("Czynsz administracyjny: ok. 800 zł (w tym zaliczki na media)", 800)]
    [TestCase("Czynsz administracyjny (ogrzewanie gazowe w cenie): 500 zł", 500)]
    [TestCase("Opłaty dla wspólnoty 650 zł/mies. (w tym ogrzewanie, woda i wywóz śmieci)", 650)]
    [TestCase("Czynsz administracyjny 620 zł dla jednej osoby, 700 zł dla dwóch.", 620)]
    [TestCase("Czynsz administracyjny 650 zł, z możliwością wynajęcia miejsca postojowego za 200 zł.", 650)]
    [TestCase("Miejsce postojowe 200 zł. Czynsz administracyjny 650 zł.", 650)]
    [TestCase("Cena 9000 zł + 1950 czynsz administracyjny.", 1950)]
    [TestCase("opłaty administracyjne 850 zł/mies. (zaliczki na wodę, sprzątanie części wspólnych, w tym garażu) garaż: 350 zł", 850)]
    [TestCase("Opłaty: 320 zł opłata administracyjna z ogrzewaniem - parking 150 zł miesięcznie", 320)]
    public void Reads_an_amount_with_advances_or_for_a_number_of_tenants(string description, decimal expected)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That(reading.Amounts.Select(m => m.Amount), Is.EqualTo(new[] { expected }));
    }

    // Utilities named after the amount's own item are billed on top of it.
    [TestCase("+ czynsz administracyjny 400zł + media (prąd, gaz, woda) wg zużycia", 400)]
    [TestCase("czynsz administracyjny: 370 zł / miesiąc, - media (prąd, gaz) wg zużycia", 370)]
    [TestCase("czynsz administracyjny - 1225 zł. - media (energia elektryczna, gaz) wg liczników", 1225)]
    [TestCase("czynsz administracyjny - 820 zł. * dodatkowo opłaty za prąd i wodę (wszystkie media wg liczników)", 820)]
    [TestCase("Mieszkanie 10 000 zł, do tego 2 000 czynsz administracyjny + prąd.", 2000)]
    [TestCase("Opłaty: 1080 PLN czynsz administracyjny + prąd 200 PLN", 1080)]
    [TestCase("Cena 2500 zł plus czynsz 600 zł i media.", 600)]
    [TestCase("Czynsz administracyjny 450 zł oraz media (prąd, gaz) wg zużycia", 450)]
    [TestCase("Czynsz administracyjny 450 zł i dodatkowo media (prąd) wg licznika", 450)]
    [TestCase("Czynsz administracyjny 480 zł, prąd (ok. 100 zł) płatny osobno", 480)]
    public void Utilities_on_top_of_the_amount_leave_it_the_rent(string description, decimal expected)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That(reading.Amounts.Select(m => m.Amount), Is.EqualTo(new[] { expected }));
    }

    [TestCase("czynsz administracyjny: 300 zł/os.")]
    [TestCase("Czynsz administracyjny 400 zł za osobę.")]
    [TestCase("Opłaty administracyjne 250 zł od osoby miesięcznie.")]
    [TestCase("Czynsz administracyjny 350 zł na jedną osobę.")]
    [TestCase("Opłaty administracyjne 300 zł od każdej osoby.")]
    [TestCase("Czynsz administracyjny 280 zł za os. miesięcznie.")]
    [TestCase("Opłaty eksploatacyjne 250 zł na głowę.")]
    [TestCase("Czynsz administracyjny 300 zł, każda osoba płaci osobno.")]
    [TestCase("Czynsz administracyjny 850 zł (z miejscem postojowym w hali).")]
    [TestCase("Czynsz administracyjny (wraz z garażem): 900 zł.")]
    [TestCase("Opłaty administracyjne 950 zł, w tym opłata za miejsce postojowe.")]
    [TestCase("Opłaty: 900 zł czynsz administracyjny z miejscem parkingowym.")]
    [TestCase("Opłaty eksploatacyjne: ok. 1 000 zł łącznie (czynsz adm. z zal. na wodę 500 zł + zal. na prąd 200 zł)/ mies.")]
    [TestCase("CENA - 4800 zł czynsz dla właściciela - 1200 zł opłaty administracyjne oraz zaliczka na prąd - 5000 zł kaucja zwrotna")]
    [TestCase("Doliczyć należy opłaty eksploatacyjne w wysokości ok 1400 zł ze wszystkim oraz kaucję.")]
    [TestCase("Koszty: 2000 zł koszt wynajmu mieszkania ok. 300 zł czynsz administracyjny (w tym zaliczki na wodę, śmieci ) 650 zł zaliczki na prąd i gaz")]
    [TestCase("CENA I OPŁATY 4 300 zł – czynsz najmu 1 000 zł – opłaty administracyjne i media (rozliczane proporcjonalnie do zużycia) Przy podpisaniu")]
    [TestCase("Opłaty 2 700 PLN – czynsz najmu 900 PLN – opłaty administracyjne (w tym zaliczki na wszystkie media dla 1 osoby) 3 600 PLN – kaucja")]
    [TestCase("czynsz administracyjny 1300 zł - ryczałt z mediami")]
    [TestCase("Opłaty eksploatacyjne (media + Wi-Fi): 500 zł")]
    [TestCase("Opłaty eksploatacyjne z energią elektryczną: 600 zł")]
    [TestCase("Czynsz administracyjny 700 zł (w tym prąd i internet).")]
    [TestCase("opłaty administracyjne 1600 zł (w tym opłaty za prąd).")]
    [TestCase("- opłaty eksploatacyjne: około 870 PLN miesięcznie (czynsz, prąd, internet) - wymagana kaucja")]
    [TestCase("+ czynsz administracyjny 310 zł/msc (w tym 150 zł zaliczki na gaz) + śmieci")]
    [TestCase("Czynsz administracyjny 1200 zł, zawiera zaliczki za wszystkie media łącznie z internetem")]
    [TestCase("3900 PLN czynsz najmu + 1500 PLN opłaty administracyjne z zaliczkami wszystkie media - ogrzewanie, energię elektryczną")]
    [TestCase("Cena 3600 zł, 1700 zł opłaty administracyjne w tym prąd. Wymagana kaucja.")]
    [TestCase("dodatkowo opłaty eksploatacyjne w kwocie 9,42 zł/mkw. oraz media")]
    public void Leaves_out_an_amount_per_person_or_with_utilities_or_parking(string description)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That(reading.Amounts, Is.Empty);
    }

    // An amount that holds utilities is kept apart: the monthly cost takes it only when nothing else gives the rent.
    [TestCase("Opłaty 1200 zł miesięcznie opłaty administracyjne i media 1600zł prąd według zużycia", 1600)]
    [TestCase("Kawalerka, przy ul. Zakopiańskiej, 1300zl+900zl czynsz z mediami", 900)]
    [TestCase("Opłaty eksploatacyjne (media + Wi-Fi): 500 zł", 500)]
    [TestCase("czynsz administracyjny 1300 zł - ryczałt z mediami", 1300)]
    [TestCase("Opłaty dodatkowe: 1.500 zł - zaliczka na czynsz administracyjny, prąd, Internet Kaucja: 6.500 zł", 1500)]
    [TestCase("Cena 2500 zł + opłaty 200 zł za prąd i internet", 200)]
    public void Reads_an_amount_with_utilities_apart(string description, decimal expected)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That((reading.Amounts.Count, reading.AmountsWithUtilities.Select(m => m.Amount)), Is.EqualTo((0, new[] { expected })));
    }

    // Only an amount right after its own label can be a rent above the price ("odstępne 1500 zł + opłata na rzecz spółdzielni
    // 1530 zł"); one after a label joined to the price or before "kaucja" may be the total or the deposit.
    [TestCase("Kwota najmu odstępne 1500zł + opłata na rzecz spółdzielni 1530 zł w tym zaliczka na centralne ogrzewanie", true)]
    [TestCase("Cena najmu: 950 zł Opłaty administracyjne: 1 150 zł/1 osoba; 1 450 zł/2 osoby", true)]
    [TestCase("Cena najmu wraz z czynszem administracyjnym: 4 400 zł miesięcznie.", false)]
    [TestCase("Czynsz najmu: 1 700 zł. Łącznie najem i wskazana opłata administracyjna wynoszą 2 049,28 zł miesięcznie.", false)]
    [TestCase("1700 zł – miesięczny koszt najmu 450 zł – czynsz administracyjny 2000 zł – kaucja zwrotna", false)]
    [TestCase("1700 zł – miesięczny koszt najmu 450 zł – czynsz administracyjny 2000 zł – Kaucja zwrotna", false)]
    [TestCase("Opłaty 1200 zł miesięcznie opłaty administracyjne i media 1600zł prąd według zużycia", true)]
    [TestCase("Cena 1300 zł, czynsz z mediami 2200 zł.", false)]
    public void Tells_whether_the_amount_follows_its_own_label(string description, bool followsLabel)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That(reading.Amounts.Concat(reading.AmountsWithUtilities).Last().FollowsLabel, Is.EqualTo(followsLabel));
    }

    [Test]
    [TestCase("Cena 3000 zł. W czynszu administracyjnym zawarte są: zaliczka na wodę i śmieci.")]
    [TestCase("W czynsz administracyjny wliczone są zaliczki na wodę zimną i ciepłą.")]
    [TestCase("Czynsz administracyjny (wliczone zaliczki na wodę i ogrzewanie) płatny osobno.")]
    [TestCase("Miejsce postojowe wliczone w cenę najmu. Czynsz administracyjny płatny osobno.")]
    [TestCase("Akceptujemy zwierzęta bez dodatkowych opłat.")]
    [TestCase("Cena nie obejmuje czynszu administracyjnego płatnego przez najemcę.")]
    [TestCase("Koszt: 1500 zł czynszu najmu plus opłaty administracyjne według rozliczenia.")]
    [TestCase("Najem: 2600 zł duża piwnica w cenie Czynsz: ok 800 zł w zależności od zużycia")]
    [TestCase("Cena obejmuje czynsz właściciela 2300 zł + ok 600 zł czynsz administracyjny")]
    public void What_the_admin_rent_contains_does_not_mean_it_is_included(string description)
    {
        var reading = RentInDescription.Read(null, description);

        Assert.That(reading.Included, Is.False);
    }

    [Test]
    public void Reads_every_amount_and_quotes_the_words_around_it()
    {
        var reading = RentInDescription.Read("Mieszkanie 2 pokoje", "Czynsz administracyjny 400 zł. Później: czynsz do wspólnoty 450 zł.");

        Assert.That(reading.Amounts.Select(m => m.Amount), Is.EqualTo(new[] { 400m, 450m }));
        Assert.That(reading.Amounts[0].Quote, Does.StartWith("Czynsz administracyjny 400 zł"));
    }

    [Test]
    public void Reads_the_title_too()
    {
        var reading = RentInDescription.Read("Kawalerka 2000 zł + czynsz 350 zł", "Bez zwierząt.");

        Assert.That(reading.Amounts.Single().Amount, Is.EqualTo(350m));
    }
}
