using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using POS.WinUI.Core.Models.Cfd;
using POS.WinUI.Core.Services;
using POS.WinUI.ViewModels.Cashier;
using POS.WinUI.ViewModels.CustomerFacing;
using POS.WinUI.Views.Cashier.Components.Payment.CenterMethods;
using POS.WinUI.Views.CustomerFacing.Components.Standees;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;
using Xunit;

namespace POS.WinUI.Tests.Payments;

[CollectionDefinition("Bank QR WPF", DisableParallelization = true)]
public sealed class BankQrWpfCollection { }

[Collection("Bank QR WPF")]
public sealed class BankQrDisplayTests
{
    [Fact]
    public void Backend_qr_renders_on_both_displays_and_missing_details_are_not_fabricated()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var app = Application.Current ?? new Application();
                app.Resources.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Light });
                app.Resources.MergedDictionaries.Add(new ControlsDictionary());
                foreach (var file in new[] { "Colors", "Converters", "Styles" })
                    app.Resources.MergedDictionaries.Add(new ResourceDictionary
                    {
                        Source = new Uri($"pack://application:,,,/POS.WinUI;component/Resources/Styles/{file}.xaml")
                    });
                var qr = PosCashierMainViewModel.GenerateQrBitmap("UI-PREVIEW-NOT-A-PAYMENT", 260)!;
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(qr));
                using var bytes = new MemoryStream();
                encoder.Save(bytes);
                var data = "data:image/png;base64," + Convert.ToBase64String(bytes.ToArray());
                var vm = new CfdLiveCartViewModel(new SessionService());
                vm.Receive(new CfdPaymentStateMessage(new CfdPaymentStateDto(
                    "BankTransfer", 288000, 0, 0, QrDataUrl: data,
                    BankName: "TEST BANK", AccountNumber: "TEST ACCOUNT", AccountName: "UI PREVIEW",
                    TransferContent: "TEST12345", QrAmount: 188000,
                    StatusText: "Đang chờ khách thanh toán...")));
                Assert.True(vm.ShowSingleSePay);
                Assert.Contains("VIETQR", vm.PaymentMethodBadgeTitle);
                Assert.Equal(188000, vm.PaymentQrAmount);
                Assert.Equal(qr.PixelWidth, vm.PaymentQrImage!.PixelWidth);
                var cashier = new SePayCenterView { DataContext = new
                {
                    SePayCodeImage = vm.PaymentQrImage, SePayBankName = vm.PaymentBankName,
                    SePayAccountNo = vm.PaymentAccountNumber, SePayTransferContent = vm.PaymentTransferContent,
                    SePayAmount = vm.PaymentQrAmount, SePayStatus = vm.PaymentStatusText
                }};
                var customer = new CfdSePayStandee { DataContext = vm };
                foreach (var (view, name) in new (FrameworkElement, string)[] { (cashier, "cashier"), (customer, "customer") })
                {
                    var host = new Border { Width = 460, Height = 640, Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)), Child = view };
                    host.Measure(new Size(460, 640));
                    host.Arrange(new Rect(0, 0, 460, 640));
                    host.UpdateLayout();
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.DataBind);
                    var images = Descendants<Image>(view).ToArray();
                    Assert.Contains(images, image => ReferenceEquals(image.Source, vm.PaymentQrImage));
                    Assert.All(images, image => Assert.NotNull(image.Source));
                    Assert.DoesNotContain(Descendants<TextBlock>(view), text => text.Text.Contains("SePay", StringComparison.OrdinalIgnoreCase));
                    var rendered = new RenderTargetBitmap(460, 640, 96, 96, PixelFormats.Pbgra32);
                    rendered.Render(host);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(rendered));
                    var output = Path.Combine(AppContext.BaseDirectory, "qr-preview");
                    Directory.CreateDirectory(output);
                    using var file = File.Create(Path.Combine(output, name + ".png"));
                    png.Save(file);
                }
                vm.Receive(new CfdPaymentStateMessage(new CfdPaymentStateDto("BankTransfer", 288000, 0, 0)));
                Assert.Null(vm.PaymentQrImage);
                Assert.Equal("", vm.PaymentAccountNumber);
                Assert.Equal("", vm.PaymentBankName);
                Assert.Equal("", vm.PaymentAccountName);
                Assert.Equal("", vm.PaymentTransferContent);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw new Exception("Bank QR display verification failed", failure);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match) yield return match;
            foreach (var descendant in Descendants<T>(child)) yield return descendant;
        }
    }
}
