using Integration.Core.Ledger;
using Shouldly;
using Xunit;

namespace Integration.Core.Tests.Ledger;

public class LedgerIdFactoryTests
{
    [Fact]
    public void CreateId_joins_publisher_interface_and_file_name()
    {
        LedgerIdFactory.CreateId("wex", "fleettransactions", "Z_ZVehicles_20260101_010101.zip")
            .ShouldBe("wex:fleettransactions:Z_ZVehicles_20260101_010101.zip");
    }

    [Fact]
    public void PartitionKey_is_the_interface_name()
    {
        LedgerIdFactory.PartitionKey("fleettransactions").ShouldBe("fleettransactions");
    }
}
