using PayLink.BillerIntegration.Infrastructure.Settlement;
using PayLink.Shared.Exceptions;

namespace PayLink.Tests.BillerIntegration;

public class SettlementFileParserTests
{
    private readonly SettlementFileParser _parser = new();

    [Fact]
    public void ElectroCoFile_IsParsedWithAmountAndStatus()
    {
        const string content = "Reference,MeterNumber,Amount,Status\n" +
                               "9b1f3a4e-0000-0000-0000-000000000001,M-100,350.00,Paid\n" +
                               "9b1f3a4e-0000-0000-0000-000000000002,M-200,120.50,Failed\n";

        var lines = _parser.Parse("ELECTRO", content);

        Assert.Equal(2, lines.Count);
        Assert.Equal(350.00m, lines[0].Amount);
        Assert.True(lines[0].IsPaid);
        Assert.Equal(120.50m, lines[1].Amount);
        Assert.False(lines[1].IsPaid);
    }

    [Fact]
    public void NetCoFile_HasNoAmountColumn()
    {
        const string content = "Reference,Status,Message\n" +
                               "9b1f3a4e-0000-0000-0000-000000000003,Success,Paid\n";

        var lines = _parser.Parse("NETCO", content);

        Assert.Single(lines);
        Assert.Null(lines[0].Amount);
        Assert.True(lines[0].IsPaid);
    }

    [Fact]
    public void HeaderOnlyFile_IsEmpty()
    {
        Assert.Empty(_parser.Parse("ELECTRO", "Reference,MeterNumber,Amount,Status\n"));
    }

    [Fact]
    public void BlankContent_IsEmpty()
    {
        Assert.Empty(_parser.Parse("ELECTRO", "   "));
    }

    [Fact]
    public void BillerCodeMatchingIsCaseInsensitive()
    {
        Assert.True(_parser.CanParse("electro"));
        Assert.True(_parser.CanParse(" NETCO "));
        Assert.False(_parser.CanParse("AQUA"));
    }

    [Fact]
    public void UnknownBiller_Throws()
    {
        Assert.Throws<PayLink.BillerIntegration.Domain.Exceptions.BillerNotSupportedException>(
            () => _parser.Parse("AQUA", "anything"));
    }
}
