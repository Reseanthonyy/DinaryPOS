using System.Text;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Domain.Settings;
using DinaryPOS.Infrastructure.Persistence;
using DinaryPOS.Infrastructure.Persistence.Repositories;
using DinaryPOS.Infrastructure.Printing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SkiaSharp;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class TicketPrintingIntegrationTests : IDisposable
{
    private readonly string _tempDir;

    public TicketPrintingIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-printing-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Theory]
    [InlineData(TicketPaperWidth.Width80Mm, 48)]
    [InlineData(TicketPaperWidth.Width58Mm, 32)]
    public void EscPosReceiptFormatter_SaleReceipt_RespectsPaperWidthAndAutoCut(
        TicketPaperWidth paperWidth,
        int expectedMaxCols)
    {
        var formatter = new EscPosReceiptFormatter();
        var sale = BuildSampleSale(logoPath: null, isReprint: true, isCancelled: true);

        var withCut = formatter.Format(sale, paperWidth, autoCut: true);
        var withoutCut = formatter.Format(sale, paperWidth, autoCut: false);

        var lines = withCut.PlainTextPreview.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.NotEmpty(lines);
        Assert.All(lines, line => Assert.True(line.Length <= expectedMaxCols, $"Line exceeded {expectedMaxCols} chars: '{line}' ({line.Length})"));

        Assert.Contains("REIMPRESIÓN", withCut.PlainTextPreview, StringComparison.Ordinal);
        Assert.Contains("CANCELADO", withCut.PlainTextPreview, StringComparison.Ordinal);
        Assert.Contains("TOTAL:", withCut.PlainTextPreview, StringComparison.Ordinal);

        // ESC @ initialization header
        Assert.Equal(0x1B, withCut.EscPosBytes[0]);
        Assert.Equal(0x40, withCut.EscPosBytes[1]);

        // GS V 66 0 cut command present only when autoCut = true
        byte[] cutSequence = [0x1D, 0x56, 0x42, 0x00];
        Assert.True(EndsWithSequence(withCut.EscPosBytes, cutSequence));
        Assert.False(EndsWithSequence(withoutCut.EscPosBytes, cutSequence));

        // CP850 byte for 'ñ' (0xA4) must appear in Spanish text
        Assert.Contains((byte)0xA4, withCut.EscPosBytes);
    }

    [Fact]
    public void EscPosReceiptFormatter_WithLogo_EmbedsGsV0RasterCommand()
    {
        var logoPath = CreateSampleLogoPng();
        var formatter = new EscPosReceiptFormatter();
        var sale = BuildSampleSale(logoPath, isReprint: false, isCancelled: false);

        var formatted = formatter.Format(sale, TicketPaperWidth.Width80Mm, autoCut: true);

        byte[] rasterHeader = [0x1D, 0x76, 0x30, 0x00];
        Assert.True(ContainsSequence(formatted.EscPosBytes, rasterHeader));
    }

    [Fact]
    public void EscPosReceiptFormatter_CashCutAndMovement_IncludeExpectedSectionsAndSignature()
    {
        var formatter = new EscPosReceiptFormatter();
        var cut = BuildSampleCashCut(logoPath: null);
        var movement = BuildSampleCashMovement(logoPath: null);

        var cutOutput = formatter.Format(cut, TicketPaperWidth.Width80Mm, autoCut: false);
        Assert.Contains("CORTE DE CAJA", cutOutput.PlainTextPreview, StringComparison.Ordinal);
        Assert.Contains("Esperado", cutOutput.PlainTextPreview, StringComparison.Ordinal);
        Assert.Contains("Diferencia", cutOutput.PlainTextPreview, StringComparison.Ordinal);
        Assert.Contains("RETIROS", cutOutput.PlainTextPreview, StringComparison.Ordinal);

        var movementOutput = formatter.Format(movement, TicketPaperWidth.Width58Mm, autoCut: false);
        Assert.Contains("COMPROBANTE DE RETIRO", movementOutput.PlainTextPreview, StringComparison.Ordinal);
        Assert.Contains("Firma de conformidad", movementOutput.PlainTextPreview, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TicketPaperWidth.Width80Mm)]
    [InlineData(TicketPaperWidth.Width58Mm)]
    public async Task QuestPdfReceiptExporter_AllDocumentTypes_ProduceValidPdfFiles(TicketPaperWidth width)
    {
        var logoPath = CreateSampleLogoPng();
        var exporter = new QuestPdfReceiptExporter();
        ReceiptDocument[] docs =
        [
            BuildSampleSale(logoPath, isReprint: false, isCancelled: false),
            BuildSampleCashCut(logoPath),
            BuildSampleCashMovement(logoPath),
            new TestReceiptDocument(
                BuildHeader(logoPath),
                DateTimeOffset.UtcNow,
                (int)width,
                "POS-80",
                AutoCut: true),
        ];

        foreach (var doc in docs)
        {
            var pdfPath = Path.Combine(_tempDir, $"{doc.Kind}_{(int)width}.pdf");
            await exporter.ExportAsync(doc, width, pdfPath);

            Assert.True(File.Exists(pdfPath));
            var bytes = await File.ReadAllBytesAsync(pdfPath);
            Assert.True(bytes.Length > 500);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        }
    }

    [Fact]
    public async Task BusinessProfileRepository_UpsertAndGet_PersistsSingletonProfileInSqlite()
    {
        var dbPath = Path.Combine(_tempDir, "business_profile.db");
        var connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath, ForeignKeys = true }.ToString();
        var options = new DbContextOptionsBuilder<DinaryPosDbContext>()
            .UseSqlite(connectionString)
            .Options;

        var factory = new TestDbContextFactory(options);
        await using (var db = await factory.CreateDbContextAsync())
        {
            await db.Database.MigrateAsync();
        }

        var repo = new BusinessProfileRepository(factory);
        Assert.Null(await repo.GetAsync());

        var now = DateTimeOffset.UtcNow;
        var profile = BusinessProfile.CreateDefault(now);
        var update1 = profile.Update(
            "Miscelánea Doña Mari",
            "XAXX010101000",
            "Av. Hidalgo 123, Centro",
            "55 1234 5678",
            "Sucursal Principal",
            "¡Gracias por su preferencia!",
            "branding/logo_1.png",
            now);
        Assert.True(update1.IsSuccess);
        await repo.UpsertAsync(profile);

        var loaded = await repo.GetAsync();
        Assert.NotNull(loaded);
        Assert.Equal("Miscelánea Doña Mari", loaded!.BusinessName);
        Assert.Equal("XAXX010101000", loaded.TaxId);
        Assert.Equal("branding/logo_1.png", loaded.LogoRelativePath);

        // Second upsert updates existing singleton row without creating duplicates
        loaded.Update(
            "Abarrotes La Estrella",
            null,
            "Calle Juárez 45",
            "55 9876 5432",
            null,
            "No es comprobante fiscal.",
            null,
            now.AddMinutes(5));
        await repo.UpsertAsync(loaded);

        await using var verifyDb = await factory.CreateDbContextAsync();
        Assert.Equal(1, await verifyDb.BusinessProfiles.CountAsync());
        var reloaded = await repo.GetAsync();
        Assert.Equal("Abarrotes La Estrella", reloaded!.BusinessName);
        Assert.Null(reloaded.LogoRelativePath);
    }

    private string CreateSampleLogoPng()
    {
        var path = Path.Combine(_tempDir, "logo.png");
        using var bitmap = new SKBitmap(120, 48);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = SKColors.Black };
            canvas.DrawRect(10, 10, 100, 28, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.OpenWrite(path);
        data.SaveTo(stream);
        return path;
    }

    private static ReceiptHeaderInfo BuildHeader(string? logoPath)
        => new(
            BusinessName: "Abarrotes Doña Peña",
            TaxId: "XAXX010101000",
            Address: "Calle Morelos #42, Colonia Centro, CDMX",
            Phone: "55 5555 0101",
            HeaderMessage: "Horario: 8:00 a 22:00",
            FooterMessage: "¡Gracias por su compra! No es comprobante fiscal.",
            LogoAbsolutePath: logoPath);

    private static SaleReceiptDocument BuildSampleSale(string? logoPath, bool isReprint, bool isCancelled)
        => new(
            Business: BuildHeader(logoPath),
            FolioDisplay: "#000123",
            SoldAtUtc: new DateTimeOffset(2026, 12, 19, 17, 30, 0, TimeSpan.Zero),
            CashierName: "María Peña",
            CustomerName: "Público en general",
            IsReprint: isReprint,
            IsCancelled: isCancelled,
            Items:
            [
                new SaleReceiptItem(2m, "pz", "Refresco sabor naranja 600ml botella retornable", 18.50m, 10m, 3.70m, 33.30m, ReturnedQuantity: 0m),
                new SaleReceiptItem(0.5m, "kg", "Piña miel fresca", 40.00m, null, 0m, 23.20m, ReturnedQuantity: 0m),
            ],
            Subtotal: 53.30m,
            DiscountTotal: 3.70m,
            TaxTotal: 3.20m,
            Total: 56.50m,
            CashAmount: 100.00m,
            CardAmount: 0m,
            TransferAmount: 0m,
            ChangeAmount: 43.50m,
            RefundedAmount: 0m,
            Notes: "Entregar en bolsa reutilizable.");

    private static CashCutReceiptDocument BuildSampleCashCut(string? logoPath)
        => new(
            Business: BuildHeader(logoPath),
            FolioDisplay: "#CJ0007",
            StatusText: "Cerrado",
            CashierName: "María Peña",
            OpenedAtUtc: new DateTimeOffset(2026, 12, 19, 14, 0, 0, TimeSpan.Zero),
            ClosedAtUtc: new DateTimeOffset(2026, 12, 19, 22, 0, 0, TimeSpan.Zero),
            Rows:
            [
                new CashCutChannelRow("Fondo inicial", 500m, 0m, 0m, 500m),
                new CashCutChannelRow("Ventas", 1200m, 350m, 150m, 1700m),
                new CashCutChannelRow("Retiros", 200m, 0m, 0m, 200m, IsNegative: true),
                new CashCutChannelRow("Esperado", 1500m, 350m, 150m, 2000m, IsBold: true),
                new CashCutChannelRow("Contado", 1495m, 350m, 150m, 1995m, IsBold: true),
                new CashCutChannelRow("Diferencia", -5m, 0m, 0m, -5m, IsBold: true),
            ],
            Deposits: [],
            Withdrawals:
            [
                new CashCutMovementItem(new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero), "Pago compra #C00001", "Proveedor refrescos", 200m),
            ],
            Refunds: [],
            ClosingNotes: "Faltante menor de $5.00");

    private static CashMovementReceiptDocument BuildSampleCashMovement(string? logoPath)
        => new(
            Business: BuildHeader(logoPath),
            ShiftFolioDisplay: "#CJ0007",
            IsDeposit: false,
            ReasonLabel: "Pago compra #C00001",
            Concept: "Pago a proveedor de pan",
            Amount: 200.00m,
            CashierName: "María Peña",
            OccurredAtUtc: new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero),
            Notes: "Firmado por repartidor",
            ReferenceFolio: "#C00001");

    private static bool ContainsSequence(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return true;
            }
        }

        return false;
    }

    private static bool EndsWithSequence(byte[] haystack, byte[] needle)
        => haystack.Length >= needle.Length &&
           haystack.AsSpan(haystack.Length - needle.Length).SequenceEqual(needle);

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class TestDbContextFactory : IDbContextFactory<DinaryPosDbContext>
    {
        private readonly DbContextOptions<DinaryPosDbContext> _options;

        public TestDbContextFactory(DbContextOptions<DinaryPosDbContext> options)
        {
            _options = options;
        }

        public DinaryPosDbContext CreateDbContext() => new(_options);

        public Task<DinaryPosDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new DinaryPosDbContext(_options));
    }
}
