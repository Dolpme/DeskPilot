using DeskPilot.Windows;
using Xunit;

namespace DeskPilot.Windows.Tests;

public sealed class FileIdentityTests
{
    [Fact]
    public void Catalog_StableIdentitySurvivesRenameInsideOwnedFixture()
    {
        var dir=Path.Combine(Path.GetTempPath(),"DeskPilotNativeIdentity",Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        try
        {
            var before=Path.Combine(dir,"before.txt"); var after=Path.Combine(dir,"after.txt"); File.WriteAllText(before,"identity fixture");
            var catalog=new WindowsFileCatalog(); var original=catalog.Inspect(before);
            Assert.False(string.IsNullOrWhiteSpace(original.StableIdentity));
            File.Move(before,after);
            Assert.Equal(original.StableIdentity,catalog.Inspect(after).StableIdentity);
            Assert.Equal("identity fixture",File.ReadAllText(after));
        }
        finally { Directory.Delete(dir,true); }
    }
}
