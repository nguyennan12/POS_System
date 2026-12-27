using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Configuration;
using Microsoft.Win32;
using POS.Contracts.V1.Orders;
using POS.WinUI.ViewModels.Orders;
using ZXing;
using ZXing.QrCode;

namespace POS.WinUI.Core.Services;

public interface IInvoiceOutputService
{
    IReadOnlyList<string> GetPrinterNames();
    bool PrintReceipt(ReceiptDataResponse receipt, string printerName, int copies);
    bool PrintReceipt(ReceiptDataResponse receipt, string printerName, int copies, string? wifiSsid, string? wifiPassword)
        => PrintReceipt(receipt, printerName, copies);
    bool PrintSaleReceipt(ReceiptDataResponse receipt, string printerName, int copies) => false;
    bool SavePdf(byte[] bytes, string invoiceNo);
    string SaveReceiptPdf(byte[] bytes, string invoiceNo, bool reprint) => throw new NotSupportedException("Không hỗ trợ lưu PDF tự động.");
}

public sealed class InvoiceOutputService(IConfiguration configuration) : IInvoiceOutputService
{
    public const string ChoosePrinter = "Chọn máy in trong hộp thoại…";
    public const string SavePdfOption = "Lưu PDF trên máy";

    public static bool IsPhysicalPrinter(string? name) => !string.IsNullOrWhiteSpace(name) &&
        name != ChoosePrinter && name != SavePdfOption &&
        !new[] { "Microsoft Print to PDF", "Microsoft XPS", "OneNote", "Fax" }
            .Any(virtualName => name.Contains(virtualName, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<string> GetPrinterNames()
    {
        using var server = new LocalPrintServer();
        using var queues = server.GetPrintQueues();
        var names = queues.Select(q => q.Name).OrderBy(x => x).ToList();
        var configured = configuration["PrinterSettings:PrinterName"];
        if (configured != null && names.Remove(configured)) names.Insert(0, configured);
        names.Add(ChoosePrinter);
        return names;
    }

    public bool PrintReceipt(ReceiptDataResponse receipt, string printerName, int copies) =>
        PrintReceipt(receipt, printerName, copies, null, null);

    public bool PrintReceipt(ReceiptDataResponse receipt, string printerName, int copies, string? wifiSsid, string? wifiPassword)
    {
        if (!receipt.IsReprint) throw new InvalidOperationException("Phiếu in lại phải có dấu bản sao.");
        return PrintDocument(receipt, printerName, copies, wifiSsid, wifiPassword);
    }

    public bool PrintSaleReceipt(ReceiptDataResponse receipt, string printerName, int copies)
    {
        if (receipt.IsReprint || receipt.AmountPaid != receipt.GrandTotal)
            throw new InvalidOperationException("Chỉ in hóa đơn gốc khi backend đã xác nhận thanh toán đủ.");
        return PrintDocument(receipt, printerName, copies, null, null);
    }

    private bool PrintDocument(ReceiptDataResponse receipt, string printerName, int copies, string? wifiSsid, string? wifiPassword)
    {
        if (copies is < 1 or > 3) throw new InvalidOperationException("Số bản in phải từ 1 đến 3.");
        var dialog = new PrintDialog();
        using var server = new LocalPrintServer();
        using var configuredQueue = printerName == ChoosePrinter ? null : server.GetPrintQueue(printerName);
        if (printerName == ChoosePrinter)
        {
            if (dialog.ShowDialog() != true) return false;
        }
        else
        {
            dialog.PrintQueue = configuredQueue;
            dialog.PrintTicket = configuredQueue!.DefaultPrintTicket;
        }

        var width = (receipt.PaperWidth == 58 ? 58 : 80) * 96d / 25.4;
        var effectiveSsid = wifiSsid ?? receipt.WifiSsid;
        var effectivePassword = wifiPassword ?? receipt.WifiPassword;

        var document = CreateReceiptDocument(receipt, Math.Min(width, dialog.PrintableAreaWidth), effectiveSsid, effectivePassword);
        document.PageHeight = dialog.PrintableAreaHeight;
        dialog.PrintTicket ??= new PrintTicket();
        dialog.PrintTicket.CopyCount = copies;
        dialog.PrintDocument(((IDocumentPaginatorSource)document).DocumentPaginator, $"{(receipt.IsReprint ? "BẢN SAO - " : "")}{receipt.InvoiceNo}");
        return true;
    }

    public static FlowDocument CreateReceiptDocument(ReceiptDataResponse receipt, double width, string? wifiSsid = null, string? wifiPassword = null)
    {
        var effectiveWidth = Math.Max(160, width);
        var innerWidth = effectiveWidth - 16;
        var isK58 = receipt.PaperWidth == 58;

        var document = new FlowDocument
        {
            FontFamily = new FontFamily("Segoe UI"),
            TextAlignment = TextAlignment.Left,
            FontSize = isK58 ? 9.5 : 10.5,
            PageWidth = effectiveWidth,
            ColumnWidth = effectiveWidth,
            PagePadding = new Thickness(8, 10, 8, 10),
            Foreground = Brushes.Black,
            Background = Brushes.White
        };

        var textMuted = new SolidColorBrush(Color.FromRgb(0x47, 0x55, 0x69));
        var borderMuted = new SolidColorBrush(Color.FromRgb(0xCB, 0xD5, 0xE1));
        var highlightBrush = new SolidColorBrush(Color.FromRgb(0xD9, 0x77, 0x06)); // Cam ấm chuẩn POS
        static string Money(decimal amount) => InvoiceViewItem.Money(amount);

        UIElement DottedDivider() => new Border
        {
            Height = 1,
            Background = borderMuted,
            Margin = new Thickness(0, 7, 0, 7)
        };

        // 1. Header Block: Cửa hàng & Thông tin chung
        var headerPanel = new StackPanel { Width = innerWidth };

        headerPanel.Children.Add(new TextBlock
        {
            Text = receipt.StoreName,
            FontSize = isK58 ? 12.5 : 14,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 3)
        });

        foreach (var text in new[] { receipt.StoreAddress, receipt.StorePhone, receipt.ReceiptHeader })
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                headerPanel.Children.Add(new TextBlock
                {
                    Text = text,
                    FontSize = isK58 ? 8.5 : 9.5,
                    Foreground = textMuted,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 2)
                });
            }
        }

        headerPanel.Children.Add(DottedDivider());

        // 2. Tiêu đề Hóa đơn
        headerPanel.Children.Add(new TextBlock
        {
            Text = "HÓA ĐƠN BÁN HÀNG",
            FontSize = isK58 ? 12 : 13.5,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2)
        });

        if (receipt.IsReprint)
        {
            var reprintBorder = new Border
            {
                BorderBrush = Brushes.Black,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 3, 0, 5),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "BẢN SAO / REPRINT",
                    FontWeight = FontWeights.Bold,
                    FontSize = 10,
                    TextAlignment = TextAlignment.Center
                }
            };
            headerPanel.Children.Add(reprintBorder);
        }

        // Separate wrapped lines matching InvoiceDocument.cs (exported PDF) verbatim.
        var issuedVn = (receipt.IssuedAt ?? receipt.CreatedAt).ToOffset(TimeSpan.FromHours(7));
        headerPanel.Children.Add(new TextBlock
        {
            Text = $"Ngày: {issuedVn:dd/MM/yyyy HH:mm:ss} +07:00",
            FontSize = isK58 ? 8.5 : 9.5,
            Foreground = textMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 1)
        });
        headerPanel.Children.Add(new TextBlock
        {
            Text = $"Số: {receipt.InvoiceNo ?? receipt.OrderNo}",
            FontSize = isK58 ? 8.5 : 9.5,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.Black,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 1, 0, 1)
        });
        headerPanel.Children.Add(new TextBlock
        {
            Text = $"Thu ngân: {receipt.CashierName}",
            FontSize = isK58 ? 8.5 : 9.5,
            Foreground = textMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 1, 0, 1)
        });
        if (!string.IsNullOrWhiteSpace(receipt.BuyerName))
        {
            headerPanel.Children.Add(new TextBlock
            {
                Text = $"Người mua: {receipt.BuyerName}",
                FontSize = isK58 ? 8.5 : 9.5,
                Foreground = textMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 1)
            });
        }

        if (!string.IsNullOrWhiteSpace(receipt.BuyerTaxCode))
        {
            headerPanel.Children.Add(new TextBlock
            {
                Text = $"MST: {receipt.BuyerTaxCode}",
                FontSize = 9,
                Foreground = textMuted,
                Margin = new Thickness(0, 1, 0, 1)
            });
        }

        if (!string.IsNullOrWhiteSpace(receipt.BuyerAddress))
        {
            headerPanel.Children.Add(new TextBlock
            {
                Text = $"Địa chỉ: {receipt.BuyerAddress}",
                FontSize = 9,
                Foreground = textMuted,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 2)
            });
        }

        headerPanel.Children.Add(DottedDivider());
        document.Blocks.Add(new BlockUIContainer(headerPanel) { Margin = new Thickness(0) });

        // 3. Bảng Sản phẩm (Items Table)
        var tablePanel = new StackPanel { Width = innerWidth };
        var tableGrid = new Grid { Margin = new Thickness(0, 2, 0, 4) };
        tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isK58 ? 14 : 18) }); // #
        tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // Tên SP
        tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isK58 ? 24 : 28) }); // SL
        tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isK58 ? 48 : 56) }); // Đơn giá
        tableGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(isK58 ? 54 : 64) }); // Thành tiền

        // Header Row
        tableGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        void AddTableHeader(string title, int col, TextAlignment align = TextAlignment.Left)
        {
            var tb = new TextBlock
            {
                Text = title,
                FontSize = isK58 ? 8.5 : 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x33, 0x41, 0x55)),
                TextAlignment = align,
                Margin = new Thickness(0, 0, 0, 4)
            };
            Grid.SetColumn(tb, col);
            Grid.SetRow(tb, 0);
            tableGrid.Children.Add(tb);
        }

        AddTableHeader("#", 0);
        AddTableHeader("Tên sản phẩm", 1);
        AddTableHeader("SL", 2, TextAlignment.Right);
        AddTableHeader("Đơn giá", 3, TextAlignment.Right);
        AddTableHeader("Thành tiền", 4, TextAlignment.Right);

        // Item Rows
        var rowIndex = 1;
        foreach (var item in receipt.Items)
        {
            tableGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var numTb = new TextBlock
            {
                Text = rowIndex.ToString(),
                FontSize = isK58 ? 8.5 : 9.5,
                Foreground = textMuted,
                Margin = new Thickness(0, 2, 0, 2)
            };
            Grid.SetColumn(numTb, 0);
            Grid.SetRow(numTb, rowIndex);
            tableGrid.Children.Add(numTb);

            var nameTb = new TextBlock
            {
                Text = item.ProductName,
                FontSize = isK58 ? 8.5 : 9.5,
                Foreground = Brushes.Black,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 2, 2)
            };
            Grid.SetColumn(nameTb, 1);
            Grid.SetRow(nameTb, rowIndex);
            tableGrid.Children.Add(nameTb);

            var qtyTb = new TextBlock
            {
                Text = item.Qty.ToString("0.###"),
                FontSize = isK58 ? 8.5 : 9.5,
                Foreground = textMuted,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 2, 0, 2)
            };
            Grid.SetColumn(qtyTb, 2);
            Grid.SetRow(qtyTb, rowIndex);
            tableGrid.Children.Add(qtyTb);

            var priceTb = new TextBlock
            {
                Text = Money(item.UnitPrice),
                FontSize = isK58 ? 8.5 : 9.5,
                Foreground = textMuted,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 2, 0, 2)
            };
            Grid.SetColumn(priceTb, 3);
            Grid.SetRow(priceTb, rowIndex);
            tableGrid.Children.Add(priceTb);

            var totalTb = new TextBlock
            {
                Text = Money(item.LineTotal),
                FontSize = isK58 ? 8.5 : 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.Black,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(0, 2, 0, 2)
            };
            Grid.SetColumn(totalTb, 4);
            Grid.SetRow(totalTb, rowIndex);
            tableGrid.Children.Add(totalTb);

            rowIndex++;
        }

        tablePanel.Children.Add(tableGrid);
        tablePanel.Children.Add(DottedDivider());
        document.Blocks.Add(new BlockUIContainer(tablePanel) { Margin = new Thickness(0) });

        // 4. Khối Tổng kết tài chính (Totals Panel)
        var totalsPanel = new StackPanel { Width = innerWidth };

        void AddAmountRow(string label, decimal amount, bool bold = false, bool highlight = false, double customFontSize = 0)
        {
            var rowGrid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });

            var fSize = customFontSize > 0 ? customFontSize : (isK58 ? 9 : 10);
            var fg = highlight ? highlightBrush : (bold ? Brushes.Black : textMuted);

            var lbl = new TextBlock
            {
                Text = label,
                FontSize = fSize,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                Foreground = highlight ? Brushes.Black : fg
            };
            Grid.SetColumn(lbl, 0);
            rowGrid.Children.Add(lbl);

            var val = new TextBlock
            {
                Text = Money(amount),
                FontSize = highlight ? fSize + 1 : fSize,
                FontWeight = (bold || highlight) ? FontWeights.Bold : FontWeights.Normal,
                Foreground = fg,
                TextAlignment = TextAlignment.Right
            };
            Grid.SetColumn(val, 1);
            rowGrid.Children.Add(val);

            totalsPanel.Children.Add(rowGrid);
        }

        AddAmountRow("Tạm tính:", receipt.Subtotal);
        AddAmountRow("Giảm giá:", receipt.DiscountTotal);
        if (receipt.TaxTotal > 0)
        {
            AddAmountRow("Thuế GTGT:", receipt.TaxTotal);
        }

        AddAmountRow("TỔNG CỘNG:", receipt.GrandTotal, bold: true, highlight: true, customFontSize: isK58 ? 11.5 : 13);

        foreach (var payment in receipt.Payments)
        {
            AddAmountRow(InvoiceViewItem.PaymentLabel(payment.Method) + ":", payment.Amount);
        }

        AddAmountRow("Đã thanh toán:", receipt.AmountPaid);
        if (receipt.ChangeAmount > 0)
        {
            AddAmountRow("Tiền thừa:", receipt.ChangeAmount);
        }

        totalsPanel.Children.Add(DottedDivider());
        document.Blocks.Add(new BlockUIContainer(totalsPanel) { Margin = new Thickness(0) });

        // 5. Khối Tiện ích: QR Tra cứu / Thanh toán + WiFi
        var utilityPanel = new StackPanel { Width = innerWidth };
        var utilGrid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
        utilGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        utilGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Left Column: QR Code
        var qrPanel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        // A persisted invoice is already settled; never manufacture another bank payment request on a bill.
        const string qrTitle = "Tra cứu hóa đơn";
        const string qrSub = "Quét mã tra cứu";
        var qrContent = $"https://orapos.vn/tra-cuu/{receipt.InvoiceNo ?? receipt.OrderNo}";

        qrPanel.Children.Add(new TextBlock
        {
            Text = qrTitle,
            FontSize = isK58 ? 8.5 : 9.5,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            Foreground = Brushes.Black,
            Margin = new Thickness(0, 0, 0, 4)
        });

        var qrBmp = GenerateQrBitmap(qrContent, 160);
        if (qrBmp != null)
        {
            var qrImg = new Image
            {
                Source = qrBmp,
                Width = isK58 ? 52 : 66,
                Height = isK58 ? 52 : 66,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 4)
            };
            qrPanel.Children.Add(qrImg);
        }

        qrPanel.Children.Add(new TextBlock
        {
            Text = qrSub,
            FontSize = isK58 ? 7.5 : 8.5,
            Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0x74, 0x8B)),
            TextAlignment = TextAlignment.Center
        });

        Grid.SetColumn(qrPanel, 0);
        utilGrid.Children.Add(qrPanel);

        // Right Column: WiFi (matches InvoiceDocument.cs — clean text, top aligned)
        var wifiPanel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        wifiPanel.Children.Add(new TextBlock
        {
            Text = "WiFi Miễn Phí",
            FontSize = isK58 ? 8.5 : 9.5,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            Foreground = Brushes.Black,
            Margin = new Thickness(0, 0, 0, 4)
        });

        wifiPanel.Children.Add(new TextBlock
        {
            Text = $"Tên: {wifiSsid ?? receipt.WifiSsid}",
            FontSize = isK58 ? 7.5 : 8.5,
            Foreground = textMuted,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 2)
        });

        wifiPanel.Children.Add(new TextBlock
        {
            Text = $"Pass: {wifiPassword ?? receipt.WifiPassword}",
            TextWrapping = TextWrapping.Wrap,
            FontSize = isK58 ? 7.5 : 8.5,
            Foreground = textMuted,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 0, 0, 2)
        });

        if (!string.IsNullOrWhiteSpace(wifiSsid ?? receipt.WifiSsid))
        {
            Grid.SetColumn(wifiPanel, 1);
            utilGrid.Children.Add(wifiPanel);
        }

        utilityPanel.Children.Add(utilGrid);
        utilityPanel.Children.Add(DottedDivider());
        document.Blocks.Add(new BlockUIContainer(utilityPanel) { Margin = new Thickness(0) });

        // 6. Chân trang (Footer)
        var footerPanel = new StackPanel { Width = innerWidth, Margin = new Thickness(0, 2, 0, 4) };
        footerPanel.Children.Add(new TextBlock
        {
            Text = "Cảm ơn và hẹn gặp lại quý khách!",
            FontSize = isK58 ? 9.5 : 10.5,
            FontWeight = FontWeights.Bold,
            TextAlignment = TextAlignment.Center,
            Margin = new Thickness(0, 2, 0, 2)
        });

        if (!string.IsNullOrWhiteSpace(receipt.ReceiptFooter))
        {
            footerPanel.Children.Add(new TextBlock
            {
                Text = receipt.ReceiptFooter,
                FontSize = isK58 ? 8 : 9,
                Foreground = textMuted,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 1, 0, 2)
            });
        }

        document.Blocks.Add(new BlockUIContainer(footerPanel) { Margin = new Thickness(0) });

        return document;
    }

    private static BitmapSource? GenerateQrBitmap(string content, int size = 160)
    {
        try
        {
            var writer = new BarcodeWriterPixelData
            {
                Format = BarcodeFormat.QR_CODE,
                Options = new QrCodeEncodingOptions
                {
                    Height = size,
                    Width = size,
                    Margin = 1
                }
            };
            var pixelData = writer.Write(content);
            var bmp = BitmapSource.Create(
                pixelData.Width,
                pixelData.Height,
                96,
                96,
                PixelFormats.Bgra32,
                null,
                pixelData.Pixels,
                pixelData.Width * 4);
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    public string SaveReceiptPdf(byte[] bytes, string invoiceNo, bool reprint)
    {
        if (bytes.Length < 5 || !bytes.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
            throw new InvalidOperationException("Nội dung PDF không hợp lệ.");
        var directory = configuration["PrinterSettings:PdfDirectory"] ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OraPOS", "Invoices");
        Directory.CreateDirectory(directory);
        var safeName = string.Concat(invoiceNo.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..") safeName = "invoice";
        var path = Path.GetFullPath(Path.Combine(directory, safeName + (reprint ? "-REPRINT" : "") + ".pdf"));
        File.WriteAllBytes(path, bytes);
        return path;
    }

    public bool SavePdf(byte[] bytes, string invoiceNo)
    {
        var safeName = string.Concat(invoiceNo.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var dialog = new SaveFileDialog
        {
            Title = "Lưu hóa đơn bản sao", Filter = "PDF (*.pdf)|*.pdf", DefaultExt = ".pdf",
            FileName = safeName + "-REPRINT.pdf", AddExtension = true
        };
        if (dialog.ShowDialog() != true) return false;
        File.WriteAllBytes(dialog.FileName, bytes);
        return true;
    }
}
