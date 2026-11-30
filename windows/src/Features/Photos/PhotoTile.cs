using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Duet
{
    sealed class PhotoTile : INotifyPropertyChanged
    {
        public const string Template = @"
<DataTemplate>
  <Border x:Name='frame' Width='{Binding Size}' Height='{Binding Size}' Margin='0,0,6,6' CornerRadius='9' BorderThickness='2' BorderBrush='Transparent' Background='{DynamicResource SurfaceRaised}' Cursor='Hand'>
    <Grid>
      <Image Source='{Binding Image}' Stretch='UniformToFill' Margin='1'/>
      <Path x:Name='placeholder' Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Image}' Stroke='{DynamicResource TextFaint}' HorizontalAlignment='Center' VerticalAlignment='Center'/>
      <Border Visibility='{Binding Mark}' HorizontalAlignment='Left' VerticalAlignment='Bottom' Margin='6' Padding='4' CornerRadius='6' Background='{DynamicResource Scrim}'>
        <Viewbox Width='14' Height='14'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Scissors}' Stroke='White'/></Viewbox>
      </Border>
      <Border Visibility='{Binding VideoMark}' HorizontalAlignment='Left' VerticalAlignment='Bottom' Margin='6' Padding='4' CornerRadius='6' Background='{DynamicResource Scrim}'>
        <StackPanel Orientation='Horizontal'>
          <Viewbox Width='14' Height='14'><Path Style='{DynamicResource Icon}' Data='{DynamicResource Icon.Play}' Stroke='White'/></Viewbox>
          <TextBlock Text='{Binding Photo.Duration}' Foreground='White' Margin='4,0,0,0'/>
        </StackPanel>
      </Border>
    </Grid>
  </Border>
  <DataTemplate.Triggers>
    <DataTrigger Binding='{Binding Selected}' Value='True'><Setter TargetName='frame' Property='BorderBrush' Value='{DynamicResource Accent}'/></DataTrigger>
    <DataTrigger Binding='{Binding Ready}' Value='True'><Setter TargetName='placeholder' Property='Visibility' Value='Collapsed'/></DataTrigger>
  </DataTemplate.Triggers>
</DataTemplate>";

        readonly PhotosFeature photos;
        ImageSource image;
        bool requested;
        bool selected;
        double size;

        public PhotoTile(PhotosFeature photos, Photo photo, double size)
        {
            this.photos = photos;
            Photo = photo;
            this.size = size;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public Photo Photo { get; }

        public bool Ready => image != null;

        public Visibility Mark => Photo.Screenshot ? Visibility.Visible : Visibility.Collapsed;
        public Visibility VideoMark => Photo.IsVideo ? Visibility.Visible : Visibility.Collapsed;

        public double Size
        {
            get => size;
            set
            {
                if (size == value) return;
                size = value;
                Raise("Size");
            }
        }

        public bool Selected
        {
            get => selected;
            set
            {
                if (selected == value) return;
                selected = value;
                Raise("Selected");
            }
        }

        public ImageSource Image
        {
            get
            {
                if (!requested)
                {
                    requested = true;
                    Load();
                }
                return image;
            }
        }

        async void Load()
        {
            try
            {
                image = await photos.Thumbnail(Photo, 256);
                Raise("Image");
                Raise("Ready");
            }
            catch (Exception error)
            {
                requested = false;
                Log.Write("photo thumbnail: " + Log.Describe(error));
            }
        }

        void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    sealed class PhotoRow
    {
        public PhotoRow(PhotoTile[] tiles)
        {
            Tiles = tiles;
        }

        public PhotoTile[] Tiles { get; }

        public bool Same(PhotoRow other) => Tiles.SequenceEqual(other.Tiles);
    }

    sealed class PhotoDrag
    {
        PhotoTile pressed;
        Point origin;
        Task<string> full;

        public PhotoDrag(UIElement host, PhotosFeature photos, Action<PhotoTile> tapped)
        {
            host.PreviewMouseLeftButtonDown += (s, e) =>
            {
                pressed = (e.OriginalSource as FrameworkElement)?.DataContext as PhotoTile;
                if (pressed == null) return;
                origin = e.GetPosition(host);
                full = null;
            };
            host.PreviewMouseLeftButtonUp += (s, e) =>
            {
                var tile = pressed;
                pressed = null;
                if (tile != null) tapped(tile);
            };
            host.PreviewMouseMove += (s, e) =>
            {
                if (pressed == null) return;
                if (e.LeftButton != MouseButtonState.Pressed || (full != null && full.IsFaulted))
                {
                    pressed = null;
                    return;
                }
                var moved = e.GetPosition(host) - origin;
                if (Math.Abs(moved.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(moved.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                full = full ?? photos.Full(pressed.Photo);
                if (full.Status != TaskStatus.RanToCompletion) return;
                pressed = null;
                DragDrop.DoDragDrop(host, new DataObject(DataFormats.FileDrop, new[] { full.Result }), DragDropEffects.Copy);
            };
        }
    }
}
