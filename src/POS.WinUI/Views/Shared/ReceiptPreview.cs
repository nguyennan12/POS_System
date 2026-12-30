using System.Windows;
using System.Windows.Controls;
using POS.Contracts.V1.Orders;
using POS.WinUI.Core.Services;

namespace POS.WinUI.Views.Shared;

// Preview and physical printing use the same document builder and paper width.
public sealed class ReceiptPreview : FlowDocumentScrollViewer
{
    public static readonly DependencyProperty ReceiptProperty = DependencyProperty.Register(
        nameof(Receipt), typeof(ReceiptDataResponse), typeof(ReceiptPreview), new PropertyMetadata(null, OnReceiptChanged));
    public ReceiptDataResponse? Receipt
    {
        get => (ReceiptDataResponse?)GetValue(ReceiptProperty);
        set => SetValue(ReceiptProperty, value);
    }

    public ReceiptPreview()
    {
        IsToolBarVisible = false;
        Background = System.Windows.Media.Brushes.White;
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
    }

    private static void OnReceiptChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var preview = (ReceiptPreview)target;
        if (args.NewValue is not ReceiptDataResponse receipt) { preview.Document = null; return; }
        var width = (receipt.PaperWidth == 58 ? 58 : 80) * 96d / 25.4;
        preview.Width = width + 20;
        preview.Document = InvoiceOutputService.CreateReceiptDocument(receipt, width, receipt.WifiSsid, receipt.WifiPassword);
    }
}
