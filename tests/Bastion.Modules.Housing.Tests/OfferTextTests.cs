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

    [TestCase("REZERWACJA | 3 pok. | Muranów - Śródmieście | Parking")]
    [TestCase("[Rezerwacja] Nowoczesny 2-pokojowy apartament")]
    [TestCase("Zarezerwowane - Do wynajęcia dwupokojowe mieszkanie")]
    [TestCase("Przytulne mieszkanie w kameralnej kamienicy – rezerwacja")]
    public void A_reserved_flat_is_reserved(string title) => Assert.That(OfferText.IsReserved(title), Is.True);

    [Test]
    public void A_flat_by_a_nature_reserve_is_not_reserved() =>
        Assert.That(OfferText.IsReserved("Bezpośrednio | 3 pokoje (60 m²) przy Rezerwacie – Gocławek, garaż"), Is.False);

    [TestCase("Lokal użytkowy 21 m² | Poznań, Grunwald")]
    [TestCase("Biuro w Centrum")]
    [TestCase("Lokal do wynajęcia pod biuro/kancelarię/ od zaraz")]
    [TestCase("Reprezentacyjny lokal biurowy 119 m² | al. Szucha")]
    [TestCase("Magazyn/hala")]
    public void An_office_or_a_shop_is_a_commercial_unit(string title) => Assert.That(OfferText.IsCommercialUnit(title), Is.True);

    [TestCase("Mieszkanie lub biuro w centrum Poznania")]
    [TestCase("BEZPOŚREDNIO - 3 pokoje na biuro przy Placu Zawiszy")]
    [TestCase("Piękny lokal użytkowy o FUNKCJI MIESZKANIOWEJ!!!")]
    [TestCase("Fort Cze| Ostatnie piętro| Duży taras| Również na biuro|")]
    [TestCase("56 m² przy pętli Bronowice|Balicka|opcja biura")]
    [TestCase("Słoneczne 55m² | Oddzielny gabinet do pracy")]
    [TestCase("Penthouse, 5 sypialni, gabinet, garaż, taras")]
    public void A_flat_that_may_be_an_office_is_no_commercial_unit(string title) =>
        Assert.That(OfferText.IsCommercialUnit(title), Is.False);

    [TestCase(1000, "Wynajem dla pracowników – maksymalnie 4 osoby: 1000 zł od osoby + media według zużycia.")]
    [TestCase(800, "Mieszkanie, 3 pokoje do wynajęcia, cena od 800 zł/ osoba.")]
    public void A_price_per_person_is_per_person(decimal price, string description) =>
        Assert.That(OfferText.IsPricePerPerson(price, description), Is.True);

    [Test]
    public void A_fee_per_person_is_no_price_per_person() =>
        Assert.That(OfferText.IsPricePerPerson(2000, "Czynsz najmu 2000 zł + czynsz administracyjny ok 650 zł + zaliczka na media 150 zł/osobę."), Is.False);

    [TestCase(6500, "Mieszkanie", "KOSZT NAJMU: 6500 PLN/miesięcznie + 23% VAT CZYNSZ ADMINISTRACYJNY wynosi 1400 PLN")]
    [TestCase(4000, "Mieszkanie", "Cena 4000 PLN netto (+ 23 % VAT) miesięcznie + czynsz administracyjny (1100 PLN)")]
    [TestCase(9800, "Apartament", "Czynsz najmu 9 800 zł netto / 12 054 zł brutto")]
    [TestCase(3000, "Mieszkanie", "Mieszkanie do wynajęcia wyłącznie dla firm. Do podanej kwoty najmu należy doliczyć VAT.")]
    [TestCase(2800, "Nowe - 18p/Olimpijska/tylko firma FV.", "Do wynajęcia nowoczesna kawalerka.")]
    public void A_flat_for_companies_or_with_vat_on_top_is_for_companies(decimal price, string title, string description) =>
        Assert.That(OfferText.IsForCompanies(price, title, description), Is.True);

    [TestCase(2550, "Prowizja dla biura: 2550 + 23% VAT (płatna jednorazowo przy podpisaniu umowy).")]
    [TestCase(1950, "Cena najmu: 1950 zł + czynsz. Prowizja dla agencji jednomiesięczny czynsz tj.: 1950 zł + vat.")]
    [TestCase(3240, "Deposit: 4360 zł, one-time agency fee: 3240 zł + vat")]
    [TestCase(2200, "Cena: 2200 netto (dla osób prywatnych) +23 % vat (dla firm)")]
    [TestCase(3500, "Najem dla osoby prywatnej – 3 500,00 zł/mies. Najem dla firmy – 3 500,00 zł netto + 23% VAT.")]
    [TestCase(3500, "Czynsz 3500 netto + vat 23%, osoby prywatne 3500 zł (zwolnione z vat)")]
    [TestCase(3600, "Autorskie prawa majątkowe do fotografii przysługują wyłącznie firmie X. Czynsz najmu: 3 600 zł.")]
    public void A_commission_or_vat_for_companies_only_is_no_flat_for_companies(decimal price, string description) =>
        Assert.That(OfferText.IsForCompanies(price, "Mieszkanie", description), Is.False);

    [TestCase(2800, "Cena - 2800 PLN (cena jednostkowa obowiązuje przy 3 pierwszych miesiącach, potem 3200 PLN/ mc) + 530 PLN")]
    [TestCase(2000, "Promocja grudniowa! Grudzień 2026 r. – jedynie 2 000 PLN za cały miesiąc najmu. Od stycznia 2027 r. – czynsz najmu 3 500 PLN miesięcznie.")]
    [TestCase(1499, "Przestronne mieszkanie. Pierwsze 3 miesiące za 1499 zł.")]
    [TestCase(1500, "Promocja! Finanse: tylko 1500 zł - czynsz najmu - przez pierwsze 6 miesięcy, 500 zł - opłaty administracyjne")]
    [TestCase(2200, "Czynsz najmu całoroczny 2 500 zł UWAGA: promocja do maja: 2200 zł")]
    [TestCase(1999, "Czynsz najmu na pierwsze 6 miesięcy to 1999 zł, następne 6 miesięcy 2100 zł")]
    public void A_price_for_the_first_months_is_a_promotion(decimal price, string description) =>
        Assert.That(OfferText.IsPromotion(price, "Mieszkanie", description), Is.True);

    [TestCase(2850, "Oferta specjalna! Wynajmij mieszkanie i skorzystaj z promocji – miejsce parkingowe 50% taniej. Czynsz 2850 zł.")]
    [TestCase(2900, "Promocja: pierwszy miesiąc bez prowizji. Czynsz najmu 2900 zł, czynsz administracyjny 600 zł.")]
    public void A_promotion_of_something_else_is_no_promotion(decimal price, string description) =>
        Assert.That(OfferText.IsPromotion(price, "Mieszkanie", description), Is.False);
}
