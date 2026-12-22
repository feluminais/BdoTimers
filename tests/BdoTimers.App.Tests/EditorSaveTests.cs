using BdoTimers.App.ViewModels.Panels;
using System.IO;

namespace BdoTimers.App.Tests;

public class EditorSaveTests
{
    [Fact]
    public void AFailedSaveKeepsAMessageUntilARetrySucceeds()
    {
        var state = new EditorSave();
        Assert.False(state.Run(() => throw new IOException("Disk full")));
        Assert.NotNull(state.Error);
        Assert.True(state.Run(() => { }));
        Assert.Null(state.Error);
    }
}
