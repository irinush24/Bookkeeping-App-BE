using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BookshopApp.Repository.Tests;

public class DataProtectionKeyModelTests
{
    // The keys that encrypt the sign-in cookie live in the database, so a container restart keeps people signed in.
    [Fact]
    public void DataProtectionKeys_table_is_in_the_model()
    {
        var entity = ModelTestHelper.BuildModel().FindEntityType(typeof(DataProtectionKey));

        Assert.NotNull(entity);
        Assert.Equal("DataProtectionKeys", entity.GetTableName());
    }
}
