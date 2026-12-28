using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Stripe;
using Stripe.Checkout;
using TailoredApps.Shared.Payments.Provider.Stripe;
using Xunit;

namespace TailoredApps.Shared.Payments.Tests;

/// <summary>
/// The request Stripe.net really sends: the payment methods have to reach Stripe under the name its API accepts.
/// </summary>
public class StripePaymentMethodsTests
{
    [Theory]
    [InlineData("PLN", "allowed_payment_method_types[0]=card&allowed_payment_method_types[1]=blik")]
    [InlineData("EUR", "allowed_payment_method_types[0]=card&allowed_payment_method_types[1]=sepa_debit")]
    [InlineData("USD", "allowed_payment_method_types[0]=card")]
    public async Task When_Session_Is_Created_Should_Limit_The_Payment_Methods(string currency, string expected)
    {
        var gateway = new RecordingHandler();
        using var http = new HttpClient(gateway);
        var client = new StripeClient("sk_test_x", httpClient: new SystemNetHttpClient(http));
        var caller = new StripeServiceCaller(
            Options.Create(new StripeServiceOptions { SecretKey = "sk_test_x", SuccessUrl = "https://shop.example/ok" }),
            new SessionService(client));

        var session = await caller.CreateCheckoutSessionAsync(new PaymentRequest("Stripe", 10m, currency) { Title = "Order 1" });

        Assert.Equal("cs_test_1", session.Id);
        Assert.Contains(expected, gateway.Body);
        Assert.DoesNotContain("&payment_method_types", "&" + gateway.Body);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public string Body { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = Uri.UnescapeDataString(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"id":"cs_test_1","object":"checkout.session"}""", Encoding.UTF8, "application/json"),
            };
        }
    }
}
