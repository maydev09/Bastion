using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Bastion.Modules.Housing.Infrastructure.OtoDom;

namespace Bastion.Modules.Housing.Tests;

public class OtoDomAnonymizerTests
{
    private static readonly Uri BaseUrl = new("https://www.otodom.pl");

    [Test]
    public void Keeps_an_agency_advertiser_and_masks_its_agent()
    {
        const string html = """
            <script id="__NEXT_DATA__" type="application/json">
            {"props":{"pageProps":{"contactDetails":{"name":"Anna Nowak"},
              "unifiedAd":{"ownerAccount":{"name":"Best Homes Ltd","type":"AGENCY"}},
              "ad":{"id":1,"advertiserType":"business","owner":{"name":"Best Homes Ltd","contacts":[{"name":"Anna Nowak"}]},
                "contactDetails":{"name":"Anna Nowak"},"agency":{"name":"Best Homes Ltd"}}}}}
            </script>
            """;

        var redacted = OtoDomAnonymizer.Anonymize(html, "***");

        Assert.Multiple(() =>
        {
            Assert.That(redacted, Does.Not.Contain("Anna Nowak"));
            Assert.That(redacted, Does.Contain("Best Homes Ltd"));
        });
    }

    [Test]
    public void Masks_the_advertiser_of_a_detail_page_and_keeps_the_agency()
    {
        const string html = """
            <h1>Jan Kowalski</h1>
            <script id="__NEXT_DATA__" type="application/json">
            {"props":{"pageProps":{"contactDetails":{"name":"Jan Kowalski","type":"private"},
              "unifiedAd":{"contactDetails":[{"name":"Jan Kowalski"}],"description":"<p>Call 600 100 200</p>","resolvedPhone":"600100200",
                "ownerAccount":{"name":"Jan Kowalski","type":"private"}},
              "ad":{"id":1,"description":"<p>Call 600 100 200</p>",
                "owner":{"name":"Jan Kowalski","address":"ul. Prosta 1","contacts":[{"name":"Jan Kowalski"}]},
                "contactDetails":{"name":"Jan Kowalski"},
                "agency":{"name":"Best Homes Ltd"}}}}}
            </script>
            """;

        var redacted = OtoDomAnonymizer.Anonymize(html, "***");

        Assert.Multiple(() =>
        {
            Assert.That(redacted, Does.Not.Contain("Kowalski").And.Not.Contain("Prosta").And.Not.Contain("600 100 200").And.Not.Contain("600100200"));
            Assert.That(redacted, Does.Contain("Best Homes Ltd").And.Contain("Call ***"));
        });
    }

    [Test]
    public void Masks_personal_data_and_keeps_the_rest()
    {
        const string html = """
            <div class="card">Jan Kowalski, tel. 600 100 200</div>
            <script id="__NEXT_DATA__" type="application/json">
            {"props":{"pageProps":{"userSessionId":"session-1","cookiesCategorisation":{"dfp_user_id":"ad-user-1"},"data":{"searchAds":{"items":[
              {"id":1,"title":"Mieszkanie w Łodzi","slug":"flat-ID1","estate":"FLAT","transaction":"RENT",
               "advertOwner":{"name":"Jan Kowalski","contacts":[{"name":"Jan Kowalski"}],"type":"PRIVATE"},
               "organisationAssignedMember":{"firstName":"Anna","lastName":"Nowak","userID":"42"},
               "shortDescription":"Dzwoń 600-100-200 albo pisz: jan@example.com"}
            ]}}}}}
            </script>
            """;

        var redacted = OtoDomAnonymizer.Anonymize(html, "***");
        var script = Regex.Match(redacted, """<script id="__NEXT_DATA__"[^>]*>(.*?)</script>""", RegexOptions.Singleline);
        var data = JsonNode.Parse(script.Groups[1].Value)!;
        var item = data["props"]!["pageProps"]!["data"]!["searchAds"]!["items"]![0]!;

        Assert.Multiple(() =>
        {
            Assert.That(redacted, Does.Not.Contain("Jan Kowalski").And.Not.Contain("Anna").And.Not.Contain("Nowak").And.Not.Contain("600"));
            Assert.That(redacted, Does.Not.Contain("jan@example.com").And.Not.Contain("session-1").And.Not.Contain("ad-user-1"));
            Assert.That(item["advertOwner"]!["name"]!.GetValue<string>(), Is.EqualTo("***"));
            Assert.That(item["advertOwner"]!["type"]!.GetValue<string>(), Is.EqualTo("PRIVATE"));
            Assert.That(item["organisationAssignedMember"]!["userID"]!.GetValue<string>(), Is.EqualTo("42"));
            Assert.That(item["shortDescription"]!.GetValue<string>(), Is.EqualTo("Dzwoń *** albo pisz: ***"));
            Assert.That(redacted, Does.Contain("Mieszkanie w Łodzi"));
        });
    }

    [TestCase("Dzwoń 600 100 200 lub pisz")]
    [TestCase("Dzwoń 600-100-200 lub pisz")]
    [TestCase("Dzwoń 600100200 lub pisz")]
    [TestCase("Dzwoń +48 600 100 200 lub pisz")]
    [TestCase("Dzwoń 0048600100200 lub pisz")]
    [TestCase("Dzwoń tel.600 100 200 lub pisz")]
    [TestCase("Dzwoń 600 100 200. Zapraszam")]
    [TestCase("Dzwoń 600x100x200 lub pisz")]
    [TestCase("Dzwoń .6.0.0.1.0 .0.2.0.0. lub pisz")]
    [TestCase("Dzwoń 6- 0-0-1-0-0-2-0-0 lub pisz")]
    [TestCase("Dzwoń (12) 345 67 89 lub pisz")]
    [TestCase("Dzwoń 012/423-05-04 lub pisz")]
    [TestCase("Dzwoń 600*100*200 lub pisz")]
    [TestCase("Dzwoń 600X100X200 lub pisz")]
    [TestCase("Dzwoń 600 100 200 / 601 200 300 lub pisz")]
    [TestCase("Dzwoń 600 100 200 - 601 200 300 lub pisz")]
    [TestCase("Dzwoń 600_100_200 lub pisz")]
    [TestCase("Dzwoń 600 - 100 - 200 lub pisz")]
    [TestCase("Dzwoń 600&nbsp;100&nbsp;200 lub pisz")]
    [TestCase("Dzwoń +44 7549 771459 lub pisz")]
    [TestCase("Dzwoń 004917630151566 lub pisz")]
    public void Masks_a_phone_number_however_it_is_written(string text)
    {
        Assert.That(OtoDomAnonymizer.MaskContacts(text, "***"), Does.StartWith("Dzwoń ").And.Contain("***").And.Not.Match(@"\d.*\d"));
    }

    [TestCase("Czynsz 2 500 zł + 600 zł opłat, kaucja 2.400zł.")]
    [TestCase("Dostępne od 01.12.2026 - 31.12.2027.")]
    [TestCase("Konto 12 1020 1026 0000 1202 0012 3456.")]
    [TestCase("Pokoje 12 m2, 14 m2 i 20 m2, 3 piętro z 10.")]
    [TestCase("Autobusy 105, 194, 197, 713 i 716.")]
    [TestCase("Opłaty 2400 + 600 + 50 zł.")]
    [TestCase("Cena C1-11 - 599 064 zł.")]
    public void Keeps_prices_dates_and_other_numbers(string text)
    {
        Assert.That(OtoDomAnonymizer.MaskContacts(text, "***"), Is.EqualTo(text));
    }

    // AnonymizeStoredData writes a stored page again only when anonymizing it once more changes it.
    [TestCase("otodom-listing.html")]
    public void Anonymizing_a_page_twice_changes_nothing_more(string sample)
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", sample));
        var once = OtoDomAnonymizer.Anonymize(html, "***");

        Assert.That(OtoDomAnonymizer.Anonymize(once, "***"), Is.EqualTo(once));
    }

    [Test]
    public void Parser_reads_the_same_offers_from_a_masked_page()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Samples", "otodom-listing.html"));

        var original = OtoDomListingParser.Parse(html, BaseUrl);
        var masked = OtoDomListingParser.Parse(OtoDomAnonymizer.Anonymize(html, "***"), BaseUrl);

        // Features is a list, which a record compares by reference, so it is compared on its own.
        Assert.Multiple(() =>
        {
            Assert.That(masked.Offers.Select(o => o with { Features = null }), Is.EqualTo(original.Offers.Select(o => o with { Features = null })));
            Assert.That(masked.Offers.Select(o => o.Features), Is.EqualTo(original.Offers.Select(o => o.Features)));
        });
    }
}
