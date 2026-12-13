using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Core.Tests.Theme;

public class PendingSaveTests
{
    private int saves;
    private bool fail;

    private void Save()
    {
        saves++;
        if (fail)
            throw new IOException("disk");
    }

    [Fact]
    public void NothingMarked_NothingSaved()
    {
        var pending = new PendingSave();
        pending.SaveIfDue(1000, Save);
        pending.SaveNow(Save);
        Assert.Equal(0, saves);
    }

    [Fact]
    public void AnEdit_IsSavedOnce()
    {
        var pending = new PendingSave();
        pending.Mark();
        pending.SaveIfDue(1000, Save);
        pending.SaveIfDue(60_000, Save);
        pending.SaveNow(Save);
        Assert.Equal(1, saves);
    }

    [Fact]
    public void ASaveThatFails_IsTriedAgainAfterFiveSeconds_NotEveryFrame()
    {
        var pending = new PendingSave();
        pending.Mark();
        fail = true;
        Assert.Throws<IOException>(() => pending.SaveIfDue(1000, Save));
        pending.SaveIfDue(1016, Save);
        pending.SaveIfDue(5999, Save);
        Assert.Equal(1, saves);

        fail = false;
        pending.SaveIfDue(6000, Save);
        Assert.Equal(2, saves);
        pending.SaveIfDue(60_000, Save);
        Assert.Equal(2, saves);
    }

    [Fact]
    public void ClosingTheWindow_DoesNotWaitForTheRetryDelay()
    {
        var pending = new PendingSave();
        pending.Mark();
        fail = true;
        Assert.Throws<IOException>(() => pending.SaveIfDue(1000, Save));
        fail = false;
        pending.SaveNow(Save);
        Assert.Equal(2, saves);
    }

    [Fact]
    public void ANewEdit_DoesNotWaitForTheRetryDelay()
    {
        var pending = new PendingSave();
        pending.Mark();
        fail = true;
        Assert.Throws<IOException>(() => pending.SaveIfDue(1000, Save));
        fail = false;
        pending.Mark();
        pending.SaveIfDue(1016, Save);
        Assert.Equal(2, saves);
    }
}
