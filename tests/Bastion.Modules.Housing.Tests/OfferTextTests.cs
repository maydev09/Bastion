using Bastion.Modules.Housing.Application.StatisticsExclusions;

namespace Bastion.Modules.Housing.Tests;

// The titles and texts follow real OtoDom offers (2026-11-27), shortened and without personal data.
public class OfferTextTests
{
    [TestCase("Pokój do wynajęcia, obok Punktu 44")]
    [TestCase("Od zaraz pokój  w mieszkaniu 3 pokojowym!")]
    [TestCase("Komfortowy jednoosobowy pokój do wynajęcia nr 2")]
    [TestCase("Pokoje na wynajem, idealne dla studentów!")]
    [TestCase("Wynajmę pokój w centrum Szczecina – 12m²")]
    [TestCase("Pokój w apartamentowcu blisko UŁ")]
    [TestCase("Różana Poznań - 1 pokój w 2 pokojowym mieszkaniu")]
    [TestCase("Spacer, film w ofercie. Pokój jednoosobowy, bezpłatny parking")]
    [TestCase("Marchołta - pokój do wynajęcia w mieszkaniu 3 pok.")]
    [TestCase("Nowoczesny pokój w centrum od zaraz!")]
    [TestCase("Komfortowy jednoosobowy pokój nr 3 do wynajęcia")]
    [TestCase("Duży pokój. Dla Pary lub jednej osoby")]
    [TestCase("Do wynajęcia 1 x Pokój z 2020 ! Gdańsk Centrum")]
    [TestCase("4 pokoje jednoosobowe Limanowskiego")]
    [TestCase("2 oddzielne pokoje na Morenie 1850 zł za pokój")]
    [TestCase("Pokój z dostępem do kuchni i łazienki")]
    [TestCase("Pokój z wspólną kuchnią i łazienką")]
    [TestCase("Pokój z kuchnią wspólną")]
    public void A_room_in_a_shared_flat_is_a_room(string title) => Assert.That(OfferText.IsRoom(title), Is.True);

    [TestCase("3 pokoje na wynajem | Po remoncie | Od zaraz")]
    [TestCase("Pokój z kuchnią po remoncie przy parku")]
    [TestCase("Pokój z osobną kuchną w centrum")]
    [TestCase("Pokój/Kawalerka Andersa")]
    [TestCase("Mieszkanie 2 pokoje, balkon")]
    [TestCase("ATANER 2021 R. CENTRUM DUŻE 3 POKÓJ DO PRACY ON-LINE")]
    [TestCase("3 pokoje: salon, sypialnia i pokój dla dziecka")]
    [TestCase("Pokój, oddzielna kuchnia, dobra komunikacja")]
    [TestCase("Pokój + osobna kuchnia, parking, blisko tramwaj")]
    [TestCase("Metro Racławicka, duży pokój z dużą kuchnią.")]
    [TestCase("Szwoleżerów 1 pokój 22 m2")]
    [TestCase("Centrum 1-pokój niskie koszty")]
    [TestCase("Duże, ustawne, z garderobami, możliwy 4 osobny, pokój")]
    [TestCase("Metro Słodowiec | Cisza i spokój | Balkon")]
    public void A_flat_is_no_room(string title) => Assert.That(OfferText.IsRoom(title), Is.False);

    [TestCase("Miejsce postojowe w garażu podziemnym, ul. Wschodu Słońca")]
    [TestCase("Podwójne Miejsce parkingowe w hali")]
    [TestCase("Jaśminowy Mokotów | garaż 12.5m | miejsce postojowe")]
    public void A_parking_space_is_parking(string title) => Assert.That(OfferText.IsParking(title), Is.True);

    [TestCase("Mieszkanie 2-pokojowe z balkonem i garażem")]
    [TestCase("Nowe studio Bemowo | balkon | miejsce postojowe")]
    [TestCase("Kamienica | 3 pokoje | Miejsce postojowe")]
    public void A_flat_with_a_parking_space_is_no_parking(string title) => Assert.That(OfferText.IsParking(title), Is.False);

    [TestCase("<p><b>Minimalna kwota wierzytelności do licytacji:   12 700  zł</b></p>")]
    [TestCase("Spółka ogłasza konkurs na najem lokalu mieszkalnego. Wadium: 2 600 zł.")]
    public void An_auction_or_a_tender_is_an_auction(string description) =>
        Assert.That(OfferText.IsAuction(description), Is.True);

    [TestCase("Mieszkanie dla firm Głogów ul. Jagiellońska /35zł od osoby", null)]
    [TestCase("Mieszkanie 3 pokojowe", "Najem pracowniczy dla 9 osób.")]
    [TestCase("Mieszkanie 2 pokoje", "<p>Cena 650&nbsp;zł/os. z opłatami.</p>")]
    public void Workers_quarters_or_a_price_per_person_is_per_person(string title, string? description) =>
        Assert.That(OfferText.IsPerPerson(title, description), Is.True);

    [TestCase("Kwatery pracownicze w Nysie")]
    [TestCase("Mieszkanie na wynajem pracowniczy- dla 9 osób.")]
    [TestCase("Duże mieszkanie centrum dla max.5-7 pracowników")]
    [TestCase("Wygodne mieszkanie dla Twoich pracowników")]
    [TestCase("Mieszkania/Dom dla pracowników/firm | 8-17 miejsc")]
    [TestCase("Mieszkanie/ Noclegi dla pracowników firm - 5/6 łóżek")]
    [TestCase("Mieszkanie 80 m2 dla 7-10 osób")]
    public void Housing_for_workers_is_told_by_its_title(string title) => Assert.That(OfferText.IsWorkersHousing(title), Is.True);

    [TestCase("Mieszkanie 2 pokojowe, dla studentów lub pracowników")]
    [TestCase("Kawalerka dla 1 osoby przy ul. Słowackiego")]
    [TestCase("3 pokoje mieszkanie dla 3 osób!")]
    [TestCase("Gdańsk Śródmieście I Mieszkanie dla firm")]
    [TestCase("2-pokojowe mieszkanie ul. Kwatery Głównej")]
    [TestCase("Mieszkanie z 5 miejscami parkingowymi")]
    [TestCase("Apartament z garażem do 10 miejsc parkingowych")]
    [TestCase("Mieszkanie 4 pokoje idealne dla 5 osobowej rodziny")]
    [TestCase("Kawalerka idealna dla pracownika korporacji")]
    [TestCase("Mieszkanie w kamienicy, dawniej kwaterunkowe")]
    public void A_flat_that_names_workers_or_people_is_no_housing_for_workers(string title) =>
        Assert.That(OfferText.IsWorkersHousing(title), Is.False);

    [Test]
    public void Utilities_per_person_alone_are_no_price_per_person() =>
        Assert.That(OfferText.IsPerPerson("Mieszkanie 2 pokoje", "Cena 2500 zł, media według zużycia."), Is.False);

    [TestCase("Mieszkanie przy ul. Wolskiego - MIESZKANIE ZA REMONT", null)]
    [TestCase("BEZCZYNSZOWE", "Mieszkanie wymagające prac remontowych w zamian za obniżony czynsz.")]
    public void A_flat_let_for_renovating_it_is_rent_for_renovation(string title, string? description) =>
        Assert.That(OfferText.IsRentForRenovation(title, description), Is.True);
}
