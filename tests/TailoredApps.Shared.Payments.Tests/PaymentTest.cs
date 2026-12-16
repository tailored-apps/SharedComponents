using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Primitives;
using Moq;
using TailoredApps.Shared.Payments.Provider.CashBill;
using TailoredApps.Shared.Payments.Provider.CashBill.Models;
using Xunit;

namespace TailoredApps.Shared.Payments.Tests;

public class PaymentTest
{

    [Fact]
    public async Task CanRequestPaymentProvidersEmpty()
    {
        var host = Host.CreateDefaultBuilder()
             .ConfigureAppConfiguration(a => a.AddEnvironmentVariables())
             .ConfigureServices((_, services) =>
             {
                 services.AddPayments();
             }).Build();

        var paymentService = host.Services.GetService<IPaymentService>();
        var providers = await paymentService.GetProviders();
        Assert.Empty(providers);
    }


    [Fact]
    public async Task CanRequestPaymentProvidersOnCashbillAndRequestTransaction()
    {
        // Mocked — replaces real HTTP call to CashBill API.
        // Remove mock and restore real caller when CashBill sandbox credentials are available.
        var callerMock = new Mock<ICashbillServiceCaller>();
        callerMock.Setup(c => c.GetPaymentChannels("PLN", It.IsAny<CancellationToken>()))
                  .ReturnsAsync(new List<PaymentChannels>
                  {
                      new() { Id = "blik_pbl", AvailableCurrencies = ["PLN"], Name = "BLIK" },
                  });
        callerMock.Setup(c => c.GeneratePayment(It.IsAny<Provider.CashBill.PaymentRequest>(), It.IsAny<CancellationToken>()))
                  .ReturnsAsync(new PaymentStatus
                  {
                      Id = "TEST_CASHBILL_001",
                      Status = "Start",
                      PaymentProviderRedirectUrl = "https://pay.cashbill.pl/pay/TEST_CASHBILL_001",
                  });
        callerMock.Setup(c => c.GetPaymentStatus("TEST_CASHBILL_001", It.IsAny<CancellationToken>()))
                  .ReturnsAsync(new PaymentStatus { Id = "TEST_CASHBILL_001", Status = "Start" });

        var host = Host.CreateDefaultBuilder()
             .ConfigureAppConfiguration(a => a.AddEnvironmentVariables())
             .ConfigureServices((_, services) =>
             {
                 services.RegisterCashbillProvider();
                 services.AddTransient(_ => callerMock.Object);
                 services.AddPayments()
                    .RegisterPaymentProvider<CashBillProvider>();
             });
        var builder = host.Build();
        var paymentService = builder.Services.GetService<IPaymentService>();
        var providers = await paymentService.GetProviders();
        var cashbill = await paymentService.GetProviders();
        var cashbillChannels = await paymentService.GetChannels(cashbill.Single(z => z.Id == "Cashbill").Id, "PLN");

        Assert.NotEmpty(cashbillChannels);


        var payment = await paymentService.RegisterPayment(new PaymentRequest
        {
            PaymentProvider = cashbill.Single(z => z.Id == "Cashbill").Id,
            PaymentChannel = cashbillChannels.Single().Id,
            Amount = 1.29m,
            AdditionalData = "na fajki",
            City = "Kraśnik",
            Country = "Polska",
            Currency = "PLN",
            Description = "Kraśnik wolny od 5G",
            Email = "kaczynski.to@i.caly.pis.pl",
            FirstName = "Vateusz",
            Surname = "Morawiecki",
            Flat = "666",
            House = "333",
            PaymentModel = PaymentModel.OneTime,
            PostCode = "99-666",
            Referer = "Sylwester marzeń",
            Street = "Kurska 20",
            Title = "Pięć gwiazdek trzy gwiazdki i konfederację!"
        });

        Assert.NotNull(payment);
        Assert.NotEmpty(payment.RedirectUrl);
        Assert.Equal(PaymentStatusEnum.Created, payment.PaymentStatus);

        var status = await paymentService.GetStatus(cashbill.Single(z => z.Id == "Cashbill").Id, payment.PaymentUniqueId);
        Assert.NotNull(status);
        Assert.Equal(PaymentStatusEnum.Created, status.PaymentStatus);
    }


    [Fact]
    public async Task TransactionChange()
    {
        // The whole path down to HttpClient, with a gateway that answers here: the real one is not always there.
        var gateway = new CashBillGateway();
        using var host = Host.CreateDefaultBuilder()
             .ConfigureServices((_, services) =>
             {
                 services.RegisterCashbillProvider();
                 services.AddHttpClient(CashbillHttpClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => gateway);
                 services.AddPayments()
                    .RegisterPaymentProvider<CashBillProvider>();
             }).Build();
        var paymentService = host.Services.GetRequiredService<IPaymentService>();
        var cashbill = (await paymentService.GetProviders()).Single(z => z.Id == "Cashbill");

        var channels = await paymentService.GetChannels(cashbill.Id, "PLN");
        var payment = await paymentService.TransactionStatusChange(cashbill.Id, new TransactionStatusChangePayload
        {
            Payload = null,
            ProviderId = cashbill.Id,
            QueryParameters = new Dictionary<string, StringValues>
            {
                { "cmd", "transactionStatusChanged" },
                { "args", "TEST_6f7zsddbw" },
                { "sign", "2050dc9f7149ef52d07f621d7d0d41b6" },   // MD5 of cmd, args and the secret in appsettings.json
            }
        });

        Assert.Equal("blik", Assert.Single(channels).Id);   // the other channel does not take PLN
        Assert.Equal("TEST_6f7zsddbw", payment.PaymentUniqueId);
        Assert.Equal(PaymentStatusEnum.Finished, payment.PaymentStatus);
        Assert.Equal(
            ["/testws/rest/paymentchannels/integrationtest.tailoredapps.pl", "/testws/rest/payment/integrationtest.tailoredapps.pl/TEST_6f7zsddbw"],
            gateway.Paths);
    }

    private sealed class CashBillGateway : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            var answer = path.Contains("/paymentchannels/")
                ? """[{"id":"blik","name":"BLIK","availableCurrencies":["PLN"]},{"id":"card","name":"Card","availableCurrencies":["EUR"]}]"""
                : """{"id":"TEST_6f7zsddbw","status":"PositiveFinish"}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") });
        }
    }
}
