using NUnit.Framework;

namespace MHGameWork.MultiBrowser
{
    /// <summary>
    /// The Auto layout's dock from a window's size: the line (1100 px wide and 2.5 times as wide as high) makes a bottom dock, and a
    /// bottom dock stays one until the window is 10 % under the line in either measure
    /// </summary>
    [TestFixture]
    public class MultiBrowserDockTests
    {
        [Test]
        public void Choose_OnOrOverTheLineIsBottom_ASideDockNeedsTheWholeLine_ABottomDockStaysUntilTenPercentUnderIt()
        {
            var fromSide = new[]
            {
                MultiBrowserAutoDock.Choose(1100, 440, MultiBrowserDock.Side), MultiBrowserAutoDock.Choose(1800, 350, MultiBrowserDock.Side),
                MultiBrowserAutoDock.Choose(1099, 300, MultiBrowserDock.Side), MultiBrowserAutoDock.Choose(1100, 441, MultiBrowserDock.Side),
                MultiBrowserAutoDock.Choose(1100, 680, MultiBrowserDock.Side)
            };
            var fromBottom = new[]
            {
                MultiBrowserAutoDock.Choose(990, 440, MultiBrowserDock.Bottom), MultiBrowserAutoDock.Choose(1100, 488, MultiBrowserDock.Bottom),
                MultiBrowserAutoDock.Choose(989, 300, MultiBrowserDock.Bottom), MultiBrowserAutoDock.Choose(1100, 489, MultiBrowserDock.Bottom)
            };

            CollectionAssert.AreEqual(new[]
            {
                MultiBrowserDock.Bottom, MultiBrowserDock.Bottom, MultiBrowserDock.Side, MultiBrowserDock.Side, MultiBrowserDock.Side
            }, fromSide);
            CollectionAssert.AreEqual(new[] { MultiBrowserDock.Bottom, MultiBrowserDock.Bottom, MultiBrowserDock.Side, MultiBrowserDock.Side }, fromBottom);
        }
    }
}
