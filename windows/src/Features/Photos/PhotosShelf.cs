using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace Duet
{
    sealed class PhotosShelf : Page
    {
        const int Rows = 2;
        const int Fewest = 3;
        const double Usual = 130;
        const double Gap = 6;

        static readonly string Layout = @"
<Grid>
  <TextBlock x:Name='EmptyText' Style='{DynamicResource Muted}'/>
  <UniformGrid x:Name='TileSkeleton' Columns='3' Visibility='Collapsed' VerticalAlignment='Top'>"
            + string.Concat(Enumerable.Repeat("<Border Style='{DynamicResource Skeleton}' Height='84' CornerRadius='9' Margin='0,0,6,6'/>", Rows * Fewest)) + @"
  </UniformGrid>
  <ItemsControl x:Name='Tiles' Focusable='False'>
    <ItemsControl.ItemsPanel><ItemsPanelTemplate><WrapPanel/></ItemsPanelTemplate></ItemsControl.ItemsPanel>
    <ItemsControl.ItemTemplate>" + PhotoTile.Template + @"</ItemsControl.ItemTemplate>
  </ItemsControl>
</Grid>";

        readonly PhotosFeature photos;
        readonly ItemsControl tiles;
        List<PhotoTile> shown = new List<PhotoTile>();

        public PhotosShelf(PhoneLink link, PhotosFeature photos) : base(link, new Feature[] { photos }, Layout)
        {
            this.photos = photos;
            tiles = Find<ItemsControl>("Tiles");
            new PhotoDrag(tiles, photos, tile =>
            {
                photos.Select(tile.Photo.Id);
                photos.RequestOpen();
            });
            tiles.SizeChanged += (s, e) =>
            {
                if (!e.WidthChanged) return;
                Render();
                Size();
            };
        }

        protected override void Shown() => photos.Viewing(true);

        protected override void Hidden() => photos.Viewing(false);

        int Across => Math.Max(Fewest, (int)(tiles.ActualWidth / Usual));

        void Size()
        {
            foreach (var tile in shown) tile.Size = tiles.ActualWidth > 0 ? Math.Floor(tiles.ActualWidth / Across) - Gap : 86;
        }

        public override void Render()
        {
            var latest = photos.Items.Take(Rows * Across).ToList();
            if (!latest.Select(photo => photo.Id).SequenceEqual(shown.Select(tile => tile.Photo.Id)))
            {
                shown = latest.Select(photo => shown.FirstOrDefault(tile => tile.Photo.Id == photo.Id) ?? new PhotoTile(photos, photo, 86)).ToList();
                Size();
                tiles.ItemsSource = shown;
            }
            var loading = shown.Count == 0 && Link.IsConnected && photos.Loading;
            Show("TileSkeleton", loading);
            Show("EmptyText", shown.Count == 0 && !loading);
            Text("EmptyText", Link.IsConnected ? "No photos yet" : "Your latest photos show up here.");
        }
    }
}
