using POS.Application.UseCases.Invoices.DTOs;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace POS.Infrastructure.Reports;

internal static class InvoiceDocument
{
    public static IDocument Create(InvoiceReceiptDto invoice, string fontFamily) => Document.Create(document =>
    {
        var receipt = invoice.Receipt;
        var isK58 = invoice.PaperWidth == 58;
        var widthPoints = (isK58 ? 58f : 80f) * 72f / 25.4f;

        document.Page(page =>
        {
            page.ContinuousSize(widthPoints);
            page.MarginHorizontal(isK58 ? 6 : 10);
            page.MarginVertical(8);
            page.DefaultTextStyle(x => x.FontFamily(fontFamily).FontSize(isK58 ? 7.5f : 8.5f).LineHeight(1.3f).BreakAnywhere());

            page.Content().Column(column =>
            {
                // Dotted line helper
                void DottedDivider()
                {
                    column.Item().PaddingVertical(3).AlignCenter().Text("- - - - - - - - - - - - - - - - - - - - - - - - - - - - - - -")
                        .FontSize(7).FontColor("#CBD5E1");
                }

                // 1. Tên cửa hàng & Thông tin
                column.Item().AlignCenter().Text(ReceiptFormatting.Text(receipt.StoreName))
                    .Bold().FontSize(isK58 ? 10.5f : 12f);

                foreach (var text in new[] { receipt.StoreAddress, receipt.StorePhone, receipt.ReceiptHeader })
                {
                    if (!string.IsNullOrWhiteSpace(text))
                    {
                        column.Item().AlignCenter().Text(ReceiptFormatting.Text(text))
                            .FontSize(isK58 ? 6.5f : 7.5f).FontColor("#475569");
                    }
                }

                DottedDivider();

                // 2. Tiêu đề HÓA ĐƠN BÁN HÀNG
                column.Item().AlignCenter().Text("HÓA ĐƠN BÁN HÀNG")
                    .Bold().FontSize(isK58 ? 10f : 11.5f);

                if (invoice.IsReprint)
                {
                    column.Item().PaddingVertical(2).AlignCenter()
                        .Border(0.8f).BorderColor("#000000").PaddingHorizontal(6).PaddingVertical(1)
                        .Text("BẢN SAO / REPRINT").Bold().FontSize(7.5f);
                }

                // Meta: Ngày giờ & Số HĐ
                column.Item().PaddingTop(2).Row(row =>
                {
                    row.RelativeItem().Text("Ngày: " + ReceiptFormatting.Timestamp(invoice.IssuedAt))
                        .FontSize(isK58 ? 6.5f : 7f).FontColor("#475569");
                    row.AutoItem().Text("Số: " + ReceiptFormatting.Text(invoice.InvoiceNo))
                        .Bold().FontSize(isK58 ? 6.5f : 7.5f);
                });

                // Meta: Thu ngân & Người mua
                column.Item().Row(row =>
                {
                    row.RelativeItem().Text("Thu ngân: " + ReceiptFormatting.Text(receipt.CashierName))
                        .FontSize(isK58 ? 6.5f : 7.5f).FontColor("#475569");
                    if (invoice.BuyerName is not null)
                    {
                        row.AutoItem().Text("Người mua: " + ReceiptFormatting.Text(invoice.BuyerName))
                            .FontSize(isK58 ? 6.5f : 7.5f).FontColor("#475569");
                    }
                });

                if (invoice.BuyerTaxCode is not null)
                {
                    column.Item().Text("MST: " + ReceiptFormatting.Text(invoice.BuyerTaxCode))
                        .FontSize(isK58 ? 6.5f : 7f).FontColor("#475569");
                }

                if (invoice.BuyerAddress is not null)
                {
                    column.Item().Text("Địa chỉ: " + ReceiptFormatting.Text(invoice.BuyerAddress))
                        .FontSize(isK58 ? 6.5f : 7f).FontColor("#475569");
                }

                DottedDivider();

                // 3. Bảng Sản phẩm
                column.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.ConstantColumn(isK58 ? 12 : 14); // #
                        columns.RelativeColumn(1f);              // Tên sản phẩm
                        columns.ConstantColumn(isK58 ? 20 : 24); // SL
                        columns.ConstantColumn(isK58 ? 42 : 50); // Đơn giá
                        columns.ConstantColumn(isK58 ? 48 : 56); // Thành tiền
                    });

                    table.Header(header =>
                    {
                        header.Cell().PaddingBottom(2).Text("#").Bold().FontSize(isK58 ? 6.5f : 7.5f);
                        header.Cell().PaddingBottom(2).Text("Tên sản phẩm").Bold().FontSize(isK58 ? 6.5f : 7.5f);
                        header.Cell().PaddingBottom(2).AlignRight().Text("SL").Bold().FontSize(isK58 ? 6.5f : 7.5f);
                        header.Cell().PaddingBottom(2).AlignRight().Text("Đơn giá").Bold().FontSize(isK58 ? 6.5f : 7.5f);
                        header.Cell().PaddingBottom(2).AlignRight().Text("Thành tiền").Bold().FontSize(isK58 ? 6.5f : 7.5f);
                    });

                    var idx = 1;
                    foreach (var item in receipt.Items)
                    {
                        table.Cell().PaddingVertical(1).Text(idx.ToString()).FontSize(isK58 ? 6.5f : 7.5f).FontColor("#475569");
                        table.Cell().PaddingVertical(1).Text(ReceiptFormatting.Text(item.ProductName)).FontSize(isK58 ? 6.5f : 7.5f);
                        table.Cell().PaddingVertical(1).AlignRight().Text(ReceiptFormatting.Quantity(item.Qty)).FontSize(isK58 ? 6.5f : 7.5f).FontColor("#475569");
                        table.Cell().PaddingVertical(1).AlignRight().Text(ReceiptFormatting.Money(item.UnitPrice)).FontSize(isK58 ? 6.5f : 7.5f).FontColor("#475569");
                        table.Cell().PaddingVertical(1).AlignRight().Text(ReceiptFormatting.Money(item.LineTotal)).Bold().FontSize(isK58 ? 6.5f : 7.5f);
                        idx++;
                    }
                });

                DottedDivider();

                // 4. Khối Tổng kết tài chính
                void Amount(string label, decimal amount, bool bold = false, bool highlight = false, float customSize = 0)
                {
                    var size = customSize > 0 ? customSize : (isK58 ? 7f : 8f);
                    column.Item().PaddingVertical(1).Row(row =>
                    {
                        var left = row.RelativeItem().Text(label).FontSize(size);
                        var right = row.AutoItem().Text(ReceiptFormatting.Money(amount)).FontSize(highlight ? size + 1.5f : size);
                        if (bold || highlight)
                        {
                            left.Bold();
                            right.Bold();
                        }
                        if (highlight)
                        {
                            right.FontColor("#D97706");
                        }
                    });
                }

                Amount("Tạm tính:", receipt.Subtotal);
                Amount("Giảm giá:", receipt.DiscountTotal);
                if (receipt.TaxTotal > 0)
                {
                    Amount("Thuế GTGT:", receipt.TaxTotal);
                }

                Amount("TỔNG CỘNG:", receipt.GrandTotal, bold: true, highlight: true, customSize: isK58 ? 9.5f : 11f);

                foreach (var payment in invoice.Payments)
                {
                    Amount(ReceiptFormatting.PaymentMethod(payment.Method) + ":", payment.Amount);
                }

                Amount("Đã thanh toán:", receipt.AmountPaid);
                if (receipt.ChangeAmount > 0)
                {
                    Amount("Tiền thừa:", receipt.ChangeAmount);
                }

                DottedDivider();

                // 5. Khối Tiện ích: QR Tra cứu + WiFi
                column.Item().PaddingVertical(2).Row(row =>
                {
                    // Cột trái: QR Tra cứu hóa đơn
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().AlignCenter().Text("Tra cứu hóa đơn").Bold().FontSize(isK58 ? 6.5f : 7.5f);
                        var qrBytes = GenerateQrBytes($"https://orapos.vn/tra-cuu/{invoice.InvoiceNo}");
                        if (qrBytes != null)
                        {
                            c.Item().PaddingVertical(2).AlignCenter().Width(isK58 ? 44 : 52).Height(isK58 ? 44 : 52).Image(qrBytes);
                        }
                        c.Item().AlignCenter().Text("Quét mã tra cứu").FontSize(6).FontColor("#64748B");
                    });

                    // Cột phải: WiFi Miễn Phí
                    row.RelativeItem().Column(c =>
                    {
                        c.Item().AlignCenter().Text("📶 WiFi Miễn Phí").Bold().FontSize(isK58 ? 6.5f : 7.5f);
                        c.Item().PaddingTop(2).AlignCenter().Text("Tên: OraPOS_Store_WiFi").FontSize(isK58 ? 6f : 7f).FontColor("#475569");
                        c.Item().AlignCenter().Text("Pass: matkhaucuahang").FontSize(isK58 ? 6f : 7f).FontColor("#475569");
                    });
                });

                DottedDivider();

                // 6. Chân trang
                column.Item().PaddingTop(1).AlignCenter().Text("Cảm ơn và hẹn gặp lại quý khách! ♥")
                    .Bold().FontSize(isK58 ? 8f : 9f);

                if (!string.IsNullOrWhiteSpace(receipt.ReceiptFooter))
                {
                    column.Item().AlignCenter().Text(ReceiptFormatting.Text(receipt.ReceiptFooter))
                        .FontSize(isK58 ? 6.5f : 7f).FontColor("#475569");
                }
            });
        });
    });

    private static byte[]? GenerateQrBytes(string content)
    {
        try
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.M);
            using var qrCode = new PngByteQRCode(data);
            return qrCode.GetGraphic(4);
        }
        catch
        {
            return null;
        }
    }
}
