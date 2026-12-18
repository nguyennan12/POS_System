using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using NSubstitute;
using POS.Contracts.V1.Common;
using POS.Contracts.V1.Config;
using POS.WinUI.Core.ApiClients;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Settings;

namespace POS.WinUI.Tests.Invoices;

[Collection("Bank QR WPF")]
public sealed class PrinterSettingsTests
{
    [Fact]
    public async Task Settings_enumerates_real_queues_refreshes_and_saves_the_selected_printer()
    {
        var session = new SessionService();
        var storeId = Guid.NewGuid();
        session.SetSession("token", "refresh", Guid.NewGuid().ToString(), "Manager", "StoreManager", storeId.ToString(),
            permissions: ["config:manage_store"]);
        UpdateStoreConfigRequest? saved = null;
        using var http = new HttpClient(new Handler(async request =>
        {
            if (request.Method == HttpMethod.Put)
            {
                saved = await request.Content!.ReadFromJsonAsync<UpdateStoreConfigRequest>();
                return new(HttpStatusCode.OK) { Content = JsonContent.Create(ApiResponse<StoreConfigResponse>.Ok(new(storeId, saved!.Configs))) };
            }
            return new(HttpStatusCode.NotFound) { Content = new StringContent("{}") };
        })) { BaseAddress = new("http://localhost/") };
        var output = Substitute.For<IInvoiceOutputService>();
        output.GetPrinterNames().Returns(new[] { "Thermal A", "Thermal B", InvoiceOutputService.ChoosePrinter });
        var vm = new SettingsViewModel(new(http, session), new(http, session), new(http, session), new(http, session),
            Substitute.For<IConfirmDialogService>(), LocalizationService.Instance, session, output);
        Assert.Contains("Thermal A", vm.AvailablePorts);
        Assert.DoesNotContain(vm.AvailablePorts, p => p.Contains("COM3"));
        vm.SelectedPort = "Thermal B";
        output.GetPrinterNames().Returns(new[] { "Thermal B", "Thermal C" });
        vm.RefreshPortsCommand.Execute(null);
        Assert.Equal("Thermal B", vm.SelectedPort);
        Assert.DoesNotContain("Thermal A", vm.AvailablePorts);
        await vm.SaveAllSettingsCommand.ExecuteAsync(null);
        Assert.Equal("Thermal B", saved!.Configs["printer_name"]);
        Assert.Equal("Thermal B", saved.Configs["printer_port"]);
        output.Received(2).GetPrinterNames();
        vm.Dispose();
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => respond(request);
    }
}
