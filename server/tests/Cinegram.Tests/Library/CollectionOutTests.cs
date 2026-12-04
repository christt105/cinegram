using Xunit;
using Cinegram.Data;
using Cinegram.Library;

namespace Cinegram.Tests.Library;

public class CollectionOutTests
{
    [Fact]
    public void A_collection_says_whether_its_local_path_exists_on_disk()
    {
        var file = Path.GetTempFileName();
        try
        {
            Assert.True(CatalogEndpoints.ToOut(new Collection { Id = 1, LocalPath = file }).LocalExists);
            Assert.False(CatalogEndpoints.ToOut(new Collection { Id = 2, LocalPath = file + ".renamed" }).LocalExists);
            Assert.False(CatalogEndpoints.ToOut(new Collection { Id = 3 }).LocalExists);
        }
        finally
        {
            File.Delete(file);
        }
    }
}
