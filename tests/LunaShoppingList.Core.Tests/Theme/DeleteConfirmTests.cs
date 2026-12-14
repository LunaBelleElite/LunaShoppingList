using LunaShoppingList.Core.Theme;

namespace LunaShoppingList.Core.Tests.Theme;

/// <summary>Deleting a saved theme takes two presses, and the first is forgotten once the button is no longer shown.</summary>
public class DeleteConfirmTests
{
    private static DeleteConfirm ArmedAt(long frame, string name)
    {
        var confirm = new DeleteConfirm();
        confirm.Shown(frame);
        Assert.False(confirm.Press(name));
        return confirm;
    }

    [Fact]
    public void TheSecondPress_Deletes_AndTheOneAfterAsksAgain()
    {
        var confirm = ArmedAt(10, "b");

        Assert.True(confirm.IsArmed("b"));
        Assert.True(confirm.Press("b"));
        Assert.False(confirm.IsArmed("b"));
        Assert.False(confirm.Press("b"));
    }

    [Fact]
    public void APressOnAnotherName_ArmsThatOneInstead()
    {
        var confirm = ArmedAt(10, "b");

        Assert.False(confirm.IsArmed("B"));
        Assert.False(confirm.Press("a"));
        Assert.True(confirm.IsArmed("a"));
        Assert.False(confirm.IsArmed("b"));
    }

    [Fact]
    public void Disarm_ForgetsTheFirstPress()
    {
        var confirm = ArmedAt(10, "b");

        confirm.Disarm();

        Assert.False(confirm.IsArmed("b"));
        Assert.False(confirm.Press("b"));
    }

    [Fact]
    public void ShownEveryFrame_StaysArmed()
    {
        var confirm = ArmedAt(10, "b");

        confirm.Shown(10);
        confirm.Shown(11);
        confirm.Shown(12);

        Assert.True(confirm.IsArmed("b"));
    }

    [Theory]
    [InlineData(12)]   // one frame not shown
    [InlineData(5000)] // the window was closed for a while
    [InlineData(3)]    // the frame count started again
    public void ShownAfterAGap_IsDisarmed(long next)
    {
        var confirm = ArmedAt(10, "b");

        confirm.Shown(next);

        Assert.False(confirm.IsArmed("b"));
        Assert.False(confirm.Press("b"));
    }
}
