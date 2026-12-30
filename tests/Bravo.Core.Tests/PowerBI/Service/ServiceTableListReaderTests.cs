using Bravo.Core.PowerBI.Service;
using Xunit;

namespace Bravo.Core.Tests.PowerBI.Service;

public sealed class ServiceTableListReaderTests
{
    [Theory]
    [InlineData("[Sales]", "Sales")]
    [InlineData("[Sales [2024]]]", "Sales [2024]")]
    [InlineData("[]", "")]
    [InlineData("Sales", "Sales")]
    public void ParseUniqueName_ReturnsName(string uniqueName, string name)
    {
        Assert.Equal(name, ServiceTableListReader.ParseUniqueName(uniqueName));
    }

    [Theory]
    [InlineData("LocalDateTable_0d5bd3a8-5a1d-4a5e-9d4a-6c2f0b8f7a11", true)]
    [InlineData("DateTableTemplate_0d5bd3a8-5a1d-4a5e-9d4a-6c2f0b8f7a11", true)]
    [InlineData("LocalDateTable_Sales", false)]
    [InlineData("localdatetable_0d5bd3a8-5a1d-4a5e-9d4a-6c2f0b8f7a11", false)]
    [InlineData("Date", false)]
    public void IsAutoDateTable_RecognizesNamesOfPowerBIDesktop(string name, bool isAutoDateTable)
    {
        Assert.Equal(isAutoDateTable, ServiceTableListReader.IsAutoDateTable(name));
    }
}
