using ClosedXML.Excel;
using FluentAssertions;
using POS.Application.Abstractions.Excel;
using POS.Application.UseCases.Inventory.StockIn.Commands.ImportStockInVoucher;
using POS.Application.UseCases.Products.Commands.BulkImportProducts;
using POS.Infrastructure.Excel;

namespace POS.Infrastructure.Tests.Excel;

public class ClosedXmlExcelReaderTests
{
    private class TestItemDto
    {
        [ExcelColumn("SkuCode", Order = 1)]
        public string? SkuCode { get; set; }

        [ExcelColumn("Qty", Order = 2)]
        public decimal? Qty { get; set; }

        [ExcelColumn("ExpiryDate", Order = 3)]
        public DateOnly? ExpiryDate { get; set; }
    }

    [Fact]
    public void Read_ShouldParseDateOnlyCorrectly_FromDifferentFormats()
    {
        // Arrange
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Sheet1");
        ws.Cell(1, 1).Value = "SkuCode";
        ws.Cell(1, 2).Value = "Qty";
        ws.Cell(1, 3).Value = "ExpiryDate";

        // Row 2: Standard Date format
        ws.Cell(2, 1).Value = "SKU-001";
        ws.Cell(2, 2).Value = 10;
        ws.Cell(2, 3).Value = new DateTime(2026, 12, 31);

        // Row 3: Text dd/MM/yyyy
        ws.Cell(3, 1).Value = "SKU-002";
        ws.Cell(3, 2).Value = 25;
        ws.Cell(3, 3).Value = "15/08/2027";

        // Row 4: Text yyyy-MM-dd
        ws.Cell(4, 1).Value = "SKU-003";
        ws.Cell(4, 2).Value = 50;
        ws.Cell(4, 3).Value = "2028-05-20";

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        var bytes = ms.ToArray();

        var reader = new ClosedXmlExcelReader();

        // Act
        var result = reader.Read<TestItemDto>(bytes);

        // Assert
        result.Should().NotBeNull();
        result.Rows.Should().HaveCount(3);
        result.Rows.All(r => r.Errors.Count == 0).Should().BeTrue();

        result.Rows[0].Item.SkuCode.Should().Be("SKU-001");
        result.Rows[0].Item.Qty.Should().Be(10);
        result.Rows[0].Item.ExpiryDate.Should().Be(new DateOnly(2026, 12, 31));

        result.Rows[1].Item.SkuCode.Should().Be("SKU-002");
        result.Rows[1].Item.Qty.Should().Be(25);
        result.Rows[1].Item.ExpiryDate.Should().Be(new DateOnly(2027, 8, 15));

        result.Rows[2].Item.SkuCode.Should().Be("SKU-003");
        result.Rows[2].Item.Qty.Should().Be(50);
        result.Rows[2].Item.ExpiryDate.Should().Be(new DateOnly(2028, 5, 20));
    }

    [Fact]
    public void Read_ShouldNormalizeRequiredAndPercentSuffixes_ForTemplateHeaders()
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Sheet1");
        ws.Cell(1, 1).Value = "Mã vạch";
        ws.Cell(1, 2).Value = "Mã SKU";
        ws.Cell(1, 3).Value = "Số lượng (*)";
        ws.Cell(1, 4).Value = "Đơn giá nhập (*)";
        ws.Cell(1, 5).Value = "Số lô";
        ws.Cell(1, 6).Value = "Hạn sử dụng";

        ws.Cell(2, 1).Value = "8934673563321";
        ws.Cell(2, 2).Value = "10010484G4";
        ws.Cell(2, 3).Value = 120;
        ws.Cell(2, 4).Value = 17500;
        ws.Cell(2, 5).Value = "LOT-SUA-001";
        ws.Cell(2, 6).Value = "2027-03-31";

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        var reader = new ClosedXmlExcelReader();
        var result = reader.Read<StockInImportRowDto>(ms.ToArray());

        result.GlobalErrors.Should().BeEmpty();
        result.Rows.Should().HaveCount(1);
        result.Rows[0].Errors.Should().BeEmpty();
        result.Rows[0].Item.Barcode.Should().Be("8934673563321");
        result.Rows[0].Item.SkuCode.Should().Be("10010484G4");
        result.Rows[0].Item.Qty.Should().Be(120);
        result.Rows[0].Item.UnitPrice.Should().Be(17500);
        result.Rows[0].Item.BatchNo.Should().Be("LOT-SUA-001");
        result.Rows[0].Item.ExpiryDate.Should().Be(new DateOnly(2027, 3, 31));
    }

    [Fact]
    public void Read_ShouldNormalizeProductTemplateHeaders_WithAsteriskAndPercent()
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Sheet1");
        ws.Cell(1, 1).Value = "Tên sản phẩm (*)";
        ws.Cell(1, 2).Value = "Danh mục (*)";
        ws.Cell(1, 3).Value = "Đơn vị (*)";
        ws.Cell(1, 4).Value = "Mã SKU (*)";
        ws.Cell(1, 5).Value = "Giá vốn (*)";
        ws.Cell(1, 6).Value = "Giá bán (*)";
        ws.Cell(1, 7).Value = "Thuế suất (%)";

        ws.Cell(2, 1).Value = "Sữa tươi";
        ws.Cell(2, 2).Value = "Sữa";
        ws.Cell(2, 3).Value = "Hộp";
        ws.Cell(2, 4).Value = "SKU-01";
        ws.Cell(2, 5).Value = 10000;
        ws.Cell(2, 6).Value = 15000;
        ws.Cell(2, 7).Value = 8;

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        var reader = new ClosedXmlExcelReader();
        var result = reader.Read<ProductImportRowDto>(ms.ToArray());

        result.GlobalErrors.Should().BeEmpty();
        result.Rows.Should().HaveCount(1);
        result.Rows[0].Errors.Should().BeEmpty();
        result.Rows[0].Item.Name.Should().Be("Sữa tươi");
        result.Rows[0].Item.CategoryName.Should().Be("Sữa");
        result.Rows[0].Item.BaseUnit.Should().Be("Hộp");
        result.Rows[0].Item.SkuCode.Should().Be("SKU-01");
        result.Rows[0].Item.CostPrice.Should().Be(10000);
        result.Rows[0].Item.SellPrice.Should().Be(15000);
        result.Rows[0].Item.TaxRate.Should().Be(8);
    }
}
