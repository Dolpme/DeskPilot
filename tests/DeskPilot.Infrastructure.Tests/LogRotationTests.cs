using DeskPilot.Infrastructure.Diagnostics;

namespace DeskPilot.Infrastructure.Tests;

public sealed class LogRotationTests
{
    [Fact]
    public void ReaderWithoutDeleteSharing_DoesNotPartiallyRotateHistory()
    {
        var dir=Path.Combine(Path.GetTempPath(),"DeskPilotLogTests",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        try
        {
            var path=Path.Combine(dir,"runtime.log"); File.WriteAllText(path,new string('x',1024*1024+1));
            File.WriteAllText(path+".1","one");File.WriteAllText(path+".2","two");File.WriteAllText(path+".3","three");
            var logger=new RotatingFileLog(path);
            using(var reader=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite))
            {
                logger.Write("blocked rotation");
                Assert.Equal("one",File.ReadAllText(path+".1"));Assert.Equal("two",File.ReadAllText(path+".2"));Assert.Equal("three",File.ReadAllText(path+".3"));
            }
            logger.Write("after reader closes");
            Assert.Equal("one",File.ReadAllText(path+".2"));Assert.Equal("two",File.ReadAllText(path+".3"));
            Assert.True(new FileInfo(path+".1").Length>1024*1024);Assert.Contains("after reader closes",File.ReadAllText(path));
            Assert.False(File.Exists(path+".rotating"));
        }
        finally { Directory.Delete(dir,true); }
    }
}
