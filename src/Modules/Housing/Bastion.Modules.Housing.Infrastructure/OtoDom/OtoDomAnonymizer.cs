using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Bastion.Modules.Housing.Infrastructure.OtoDom;

public static partial class OtoDomAnonymizer
{
    private static readonly string[] PeopleFields = ["advertOwner", "organisationAssignedMember"];

    private static readonly string[] PersonalFields = ["name", "firstName", "lastName", "imageUrl", "photoURL", "imageURLSmall"];

    // A detail page repeats the advertiser in several places; an agency's own object (ad.agency) is kept.
    // The contact person of a detail page, repeated in several places; for an agency it is an agent.
    private static readonly string[][] DetailContactPaths =
        [["ad", "contactDetails"], ["contactDetails"], ["unifiedAd", "contactDetails"], ["ad", "owner", "contacts"]];

    // The advertiser: a private person is masked, an agency's name is kept (ADR 0016).
    private static readonly string[][] DetailOwnerPaths = [["ad", "owner"], ["unifiedAd", "ownerAccount"]];

    // unifiedAd repeats the offer for another part of the page, the description included.
    private static readonly string[][] DetailFreeTextPaths = [["ad", "description"], ["unifiedAd", "description"], ["unifiedAd", "aiSummary"]];

    private static readonly string[] FreeTextFields = ["shortDescription"];

    private static readonly string[] SessionFields = ["userSessionId", "unconfirmedUserAuthToken"];

    // Keeps Polish letters readable and still escapes <, > and & inside <script>.
    private static readonly JsonSerializerOptions Json = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    public static string Anonymize(string html, string anonymizationMask)
    {
        var script = OtoDomListingParser.NextDataRegex().Match(html);
        JsonNode? root;
        try
        {
            root = script.Success ? JsonNode.Parse(script.Groups[1].Value) : null;
        }
        catch (JsonException)
        {
            root = null;
        }

        if (root?["props"]?["pageProps"] is not JsonObject pageProps)
        {
            return MaskTexts(html, [], anonymizationMask);
        }

        foreach (var field in SessionFields.Where(pageProps.ContainsKey))
        {
            pageProps[field] = anonymizationMask;
        }

        if (pageProps["cookiesCategorisation"] is JsonObject cookies && cookies.ContainsKey("dfp_user_id"))
        {
            cookies["dfp_user_id"] = anonymizationMask;
        }

        var masked = new HashSet<string>(StringComparer.Ordinal);
        if (pageProps["data"]?["searchAds"]?["items"] is JsonArray items)
        {
            foreach (var node in items)
            {
                if (node is not JsonObject item)
                {
                    continue;
                }

                foreach (var field in PeopleFields)
                {
                    if (item[field] is { } person)
                    {
                        MaskPersonalFields(person, masked, anonymizationMask);
                    }
                }

                foreach (var field in FreeTextFields)
                {
                    if (item[field] is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        item[field] = MaskFreeText(text, masked, anonymizationMask);
                    }
                }
            }
        }

        if (pageProps["ad"] is JsonObject ad)
        {
            var isAgency = ad["advertiserType"] is JsonValue type && type.TryGetValue<string>(out var advertiser) && advertiser == "business";
            foreach (var path in isAgency ? DetailContactPaths : [.. DetailContactPaths, .. DetailOwnerPaths])
            {
                if (Node(pageProps, path) is { } person)
                {
                    MaskPersonalFields(person, masked, anonymizationMask);
                }
            }

            // A private advertiser's address; it is not added to the masked texts, a town name would be masked everywhere.
            if (!isAgency && ad["owner"] is JsonObject owner && owner["address"] is JsonValue)
            {
                owner["address"] = anonymizationMask;
            }

            if (pageProps["unifiedAd"] is JsonObject unifiedAd && unifiedAd["resolvedPhone"] is JsonValue)
            {
                unifiedAd["resolvedPhone"] = anonymizationMask;
            }

            foreach (var path in DetailFreeTextPaths)
            {
                if (Node(pageProps, path[..^1]) is JsonObject parent
                    && parent[path[^1]] is JsonValue value && value.TryGetValue<string>(out var text))
                {
                    parent[path[^1]] = MaskFreeText(text, masked, anonymizationMask);
                }
            }
        }

        // The offer cards in the markup repeat the names and photo links.
        var data = script.Groups[1];
        var before = MaskTexts(html[..data.Index], masked, anonymizationMask);
        var after = MaskTexts(html[(data.Index + data.Length)..], masked, anonymizationMask);
        return before + root.ToJsonString(Json) + after;
    }

    private static void MaskPersonalFields(JsonNode node, HashSet<string> masked, string anonymizationMask)
    {
        if (node is JsonArray array)
        {
            foreach (var child in array)
            {
                if (child is not null)
                {
                    MaskPersonalFields(child, masked, anonymizationMask);
                }
            }
        }
        else if (node is JsonObject obj)
        {
            foreach (var key in obj.Select(p => p.Key).ToList())
            {
                if (PersonalFields.Contains(key) && obj[key] is JsonValue value && value.TryGetValue<string>(out var text))
                {
                    masked.Add(text);
                    obj[key] = anonymizationMask;
                }
                else if (obj[key] is { } child)
                {
                    MaskPersonalFields(child, masked, anonymizationMask);
                }
            }
        }
    }

    private static JsonNode? Node(JsonNode node, string[] path)
    {
        JsonNode? current = node;
        foreach (var name in path)
        {
            current = current is JsonObject obj ? obj[name] : null;
        }

        return current;
    }

    private static string MaskTexts(string html, HashSet<string> texts, string anonymizationMask)
    {
        foreach (var text in texts.Where(t => t.Length >= 3).OrderByDescending(t => t.Length))
        {
            html = html.Replace(text, anonymizationMask, StringComparison.Ordinal);
        }

        return StrictPhoneRegex().Replace(EmailRegex().Replace(html, anonymizationMask), anonymizationMask);
    }

    // The phone numbers found are added to the masked texts: the markup repeats the free text. The strict rule runs too:
    // the wide one leaves two numbers in a row ("600 100 200 / 601 200 300"), which read as one long run of digits.
    private static string MaskFreeText(string text, HashSet<string> masked, string anonymizationMask)
    {
        string Mask(Match phone)
        {
            masked.Add(phone.Value);
            return anonymizationMask;
        }

        var withoutPhones = PhoneRegex().Replace(EmailRegex().Replace(text, anonymizationMask), Mask);
        return StrictPhoneRegex().Replace(withoutPhones, Mask);
    }

    // Masks e-mail addresses and phone numbers in a text the portal shows, such as a description stored earlier.
    public static string MaskContacts(string text, string anonymizationMask) => MaskFreeText(text, [], anonymizationMask);

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex EmailRegex();

    // For the markup, which is full of numbers (timings, drawings, file names): only a number written plainly,
    // 600 100 200, 600-100-200, 600100200 or +48 600 100 200.
    [GeneratedRegex(@"(?<![\d.,])(\+48[\s-]?)?\d{3}[\s-]?\d{3}[\s-]?\d{3}(?![\d.,])")]
    private static partial Regex StrictPhoneRegex();

    // Between the digits of a phone number in free text, as sellers hide their numbers from portals. Not a comma, a plus or
    // a semicolon: they separate lists of bus lines and amounts ("2400 + 600 + 50").
    private const string PhoneSeparator = @"(?:[\s.()xX*#_/\-–—•]|&nbsp;)";

    // In free text: nine digits, as a Polish number has (with 48 or a leading 0 before them), or a number after + or 00, with
    // up to three separators between any two digits: 600 100 200, +48 600 100 200, (12) 345 67 89, 012/423-05-04, 600x100x200,
    // 600*100*200, 600_100_200, .6.0.0 .1.0.0.2.0.0., 600 - 100 - 200, +44 7549 771459. A run of more digits (a date range,
    // a bank account) is not a phone number, so no digit may stand within three separators before or after it; nor may an
    // amount ("599 064 zł"). A number disguised further (digits as words, "OO" for zeros, four separators or more, "|", "^",
    // "=") is left as it is (maintainer 2026-12-11): every rule can be dodged, and wider rules start to mask prices.
    [GeneratedRegex(
        @"(?<!\d" + PhoneSeparator + @"{0,3})"
        + @"(?:(?:\+|00)" + PhoneSeparator + @"{0,2}\d(?:" + PhoneSeparator + @"{0,3}\d){8,13}"
        + @"|(?:48" + PhoneSeparator + @"{0,3}|0" + PhoneSeparator + @"{0,2})?\d(?:" + PhoneSeparator + @"{0,3}\d){8})"
        + @"(?!" + PhoneSeparator + @"{0,3}\d)(?!\s?(?i:zł|pln|eur))")]
    private static partial Regex PhoneRegex();
}
