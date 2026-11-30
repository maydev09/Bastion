using System.ComponentModel.DataAnnotations;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Currencies;

// Fixed rates that turn an amount into PLN, the currency the filters, the sort orders, the monthly costs and the
// statistics use. Set by hand (maintainer's decision 2026-11-30): only a few offers (about 1 in 4 000) are in euro, so a
// daily rate is not worth an outside source. The stored offer keeps the amount and currency the portal gives.
public sealed class CurrencyRateOptions
{
    public const string Section = "CurrencyRates";

    // PLN for 1 EUR: the average NBP mid rate (table A) of 2026-06-01 to 2026-11-27, 4.3382 from 128 quotes.
    [Range(0.01, 100)]
    public decimal EurToPln { get; set; } = 4.34m;

    // Rounded to grosze; null without an amount or a currency.
    public decimal? ToPln(decimal? amount, Currency? currency) => (amount, currency) switch
    {
        ({ } pln, Currency.Pln) => pln,
        ({ } eur, Currency.Eur) => Math.Round(eur * EurToPln, 2, MidpointRounding.AwayFromZero),
        _ => null,
    };
}
