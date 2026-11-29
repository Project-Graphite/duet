using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace Duet
{
    sealed class PhotosWidget : Page
    {
        static readonly string Layout = @"
<Grid>
  <TextBlock x:Name='EmptyText' Style='{DynamicResource Muted}' VerticalAlignment='Center'/>
  <StackPanel x:Name='StripSkeleton' Orientation='Horizontal' Visibility='Collapsed' VerticalAlignment='Top'>"
            + string.Concat(Enumerable.Repeat("<Border Style='{DynamicResource Skeleton}' Width='92' Height='92' CornerRadius='9' Margin='0,0,6,6'/>", 4)) + @"
  </StackPanel>
  <ItemsControl x:Name='Strip'>
    <ItemsControl.ItemsPanel><ItemsPanelTemplate><StackPanel Orientation='Horizontal'/></ItemsPanelTemplate></ItemsControl.ItemsPanel>
    <ItemsControl.ItemTemplate>" + PhotoTile.Template + @"</ItemsControl.ItemTemplate>
  </ItemsControl>
</Grid>";

        const double Slot = 98;

        readonly PhotosFeature photos;
        readonly Dictionary<string, PhotoTile> tiles = new Dictionary<string, PhotoTile>();
        List<PhotoTile> shown = new List<PhotoTile>();

        public PhotosWidget(PhoneLink link, PhotosFeature photos) : base(link, new Feature[] { photos }, Layout)
        {
            this.photos = photos;
            var strip = Find<ItemsControl>("Strip");
            new PhotoDrag(strip, photos, tile =>
            {
                photos.Select(tile.Photo.Id);
                photos.RequestOpen();
            });
            strip.SizeChanged += (s, e) => Refresh();
        }

        protected override void Shown() => photos.Viewing(true);

        protected override void Hidden() => photos.Viewing(false);

        public override void Render()
        {
            var strip = Find<ItemsControl>("Strip");
            var fit = strip.ActualWidth > 0 ? Math.Max(3, (int)(strip.ActualWidth / Slot)) : 4;
            var size = strip.ActualWidth > 0 ? Math.Floor(strip.ActualWidth / fit) - 6 : Slot - 6;
            var latest = photos.Items.Take(Link.OverRelay ? 0 : fit).ToList();
            if (!latest.Select(photo => photo.Id).SequenceEqual(shown.Select(tile => tile.Photo.Id)))
            {
                shown = latest.Select(photo =>
                {
                    if (!tiles.TryGetValue(photo.Id, out var tile)) tiles[photo.Id] = tile = new PhotoTile(photos, photo, size);
                    return tile;
                }).ToList();
                strip.ItemsSource = shown;
            }
            foreach (var tile in shown) tile.Size = size;
            var loading = shown.Count == 0 && Link.IsConnected && !Link.OverRelay && photos.Loading;
            Show("StripSkeleton", loading);
            Show("EmptyText", shown.Count == 0 && !loading);
            Text("EmptyText", Link.OverRelay ? LinkText.NeedsLocal : !Link.IsConnected ? LinkText.State(Link) : "No photos yet");
        }
    }
}
