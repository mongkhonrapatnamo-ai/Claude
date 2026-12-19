using CatPet.Engine;
using Xunit;

public class PreviewTests
{
    [Theory]
    [InlineData("pixel")]
    [InlineData("anime")]
    public void EveryPoseDrawsSomething(string style)
    {
        var p = new CatProfile { Style = style };
        foreach (var pose in CatPreview.PoseNames)
        {
            var f = CatPreview.Render(p, pose, 1.3, 1.25);
            var (x0, _, x1, _) = f.Content;
            Assert.True(x1 > x0, $"{style}/{pose} is empty");
        }
    }

    [Fact]
    public void IconIsSquareAndNotEmpty()
    {
        var icon = CatPreview.Icon(new CatProfile(), 32);
        Assert.Equal(32 * 32, icon.Length);
        Assert.Contains(icon, c => c >> 24 > 200);
    }
}
