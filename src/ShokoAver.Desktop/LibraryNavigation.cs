using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ShokoAver.Desktop;

public sealed partial class MainWindow
{
    private UIElement? libraryDetailView;
    private LibraryItem? libraryDetailItem;
    private readonly Dictionary<ScrollViewer, Point> libraryListScroll = new();
    private readonly Dictionary<ScrollViewer, Point> libraryDetailScroll = new();

    private void RememberLibraryScroll()
    {
        if (activeArtwork != "library" || content.Content is not UIElement current) return;
        var offsets = ReferenceEquals(current, libraryDetailView) ? libraryDetailScroll : libraryListScroll;
        offsets.Clear();
        void Walk(DependencyObject node)
        {
            if (node is ScrollViewer scroll) offsets[scroll] = new(scroll.HorizontalOffset, scroll.VerticalOffset);
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Walk(VisualTreeHelper.GetChild(node, i));
        }
        Walk(current);
    }

    private void RestoreLibraryScroll()
    {
        var current = content.Content;
        var offsets = (libraryDetailView is null ? libraryListScroll : libraryDetailScroll).ToArray();
        // Restore after layout; doing it while detached can clamp an offset to zero.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (activeArtwork != "library" || !ReferenceEquals(content.Content, current)) return;
            foreach (var (scroll, offset) in offsets)
            {
                scroll.ScrollToHorizontalOffset(offset.X);
                scroll.ScrollToVerticalOffset(offset.Y);
            }
        }));
    }

    private void ReturnToLibraryCollection()
    {
        detailCancellation?.Cancel();
        // Do not replace the saved collection position with the departing detail position.
        activeArtwork = "";
        libraryDetailView = null; libraryDetailItem = null; libraryDetailScroll.Clear();
        activeDetailPage = null; activeDetailBody = null; activeDetailTabs.Clear();
        Navigate("library");
    }
}
