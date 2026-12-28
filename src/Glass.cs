using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QuickSnap
{
    /// <summary>Frosted dark glass for the toolbar and menus: a blurred, tinted copy of what lies behind them.</summary>
    public static class Glass
    {
        static readonly byte[] Tint = { 0x2A, 0x25, 0x23 }; // B, G, R

        public static Brush Over(BitmapSource behind)
        {
            const int k = 8; int w = behind.PixelWidth, h = behind.PixelHeight, sw = (w + k - 1) / k, sh = (h + k - 1) / k;
            byte[] src = new byte[w * h * 4]; behind.CopyPixels(src, w * 4, 0);
            double[] a = new double[sw * sh * 3], b = new double[a.Length]; double light = 0;
            for (int y = 0; y < sh; y++) for (int x = 0; x < sw; x++)
                {
                    int ex = Math.Min(w, (x + 1) * k), ey = Math.Min(h, (y + 1) * k), n = (ex - x * k) * (ey - y * k), o = (y * sw + x) * 3;
                    for (int j = y * k; j < ey; j++) for (int i = (j * w + x * k) * 4; i < (j * w + ex) * 4; i += 4) { a[o] += src[i]; a[o + 1] += src[i + 1]; a[o + 2] += src[i + 2]; }
                    for (int c = 0; c < 3; c++) { a[o + c] /= n; light += a[o + c]; }
                }
            for (int pass = 0; pass < 2; pass++) { Smooth(a, b, sw, sh, 1, 0); Smooth(b, a, sw, sh, 0, 1); }
            double keep = Math.Min(0.5, 60 / Math.Max(1, light / a.Length)); // a bright background shows through less, so white text stays readable
            byte[] px = new byte[sw * sh * 4];
            for (int i = 0; i < sw * sh; i++) for (int c = 0; c < 3; c++) px[i * 4 + c] = (byte)Math.Min(255, a[i * 3 + c] * keep + Tint[c] * (1 - keep));
            BitmapSource s = BitmapSource.Create(sw, sh, 96, 96, PixelFormats.Bgr32, null, px, sw * 4);
            ImageBrush br = new ImageBrush(s) { Stretch = Stretch.Fill }; br.Freeze(); return br;
        }

        static void Smooth(double[] from, double[] to, int w, int h, int dx, int dy)
        {
            const int r = 3;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int c = 0; c < 3; c++)
                    {
                        double t = 0; for (int i = -r; i <= r; i++) t += from[(Math.Max(0, Math.Min(h - 1, y + i * dy)) * w + Math.Max(0, Math.Min(w - 1, x + i * dx))) * 3 + c];
                        to[(y * w + x) * 3 + c] = t / (2 * r + 1);
                    }
        }

        /// <summary>Gives every menu, tip and scroll bar of the program the same look.</summary>
        public static void Install(Application app)
        {
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Xaml));
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(Frost));
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.ClosedEvent, new RoutedEventHandler(delegate(object o, RoutedEventArgs e) { ((ContextMenu)o).ClearValue(UIElement.OpacityProperty); }));
        }

        // Menus open invisible, so the picture taken here shows only what is behind them.
        static void Frost(object o, RoutedEventArgs e)
        {
            ContextMenu m = (ContextMenu)o;
            try
            {
                Point p = m.PointToScreen(new Point(0, 0)), q = m.PointToScreen(new Point(m.ActualWidth, m.ActualHeight));
                m.Background = Over(Native.CaptureScreen(new RECT { Left = (int)p.X, Top = (int)p.Y, Right = (int)Math.Ceiling(q.X), Bottom = (int)Math.Ceiling(q.Y) }));
            }
            catch (Exception) { m.Background = Ui.Panel; } // no picture: a plain menu still works
            m.Opacity = 1;
        }

        const string Xaml = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='ContextMenu'>
  <Setter Property='Opacity' Value='0'/><Setter Property='Foreground' Value='#F2F3F5'/><Setter Property='FontSize' Value='13'/><Setter Property='FontFamily' Value='Microsoft JhengHei UI'/><Setter Property='HasDropShadow' Value='False'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
    <Border CornerRadius='10' Padding='5' BorderThickness='1' BorderBrush='#40FFFFFF' Background='{TemplateBinding Background}'><StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></Border>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='MenuItem'>
  <Setter Property='Foreground' Value='#F2F3F5'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
    <Border x:Name='bd' CornerRadius='6' Padding='6,6,18,6' Background='Transparent'><StackPanel Orientation='Horizontal'>
      <TextBlock x:Name='ck' Text='&#xE73E;' FontFamily='Segoe MDL2 Assets' FontSize='11' Width='20' VerticalAlignment='Center' Visibility='Hidden'/>
      <ContentPresenter x:Name='ic' ContentSource='Icon' VerticalAlignment='Center' Margin='0,0,10,0'/>
      <ContentPresenter ContentSource='Header' VerticalAlignment='Center' RecognizesAccessKey='False'/>
    </StackPanel></Border>
    <ControlTemplate.Triggers>
      <Trigger Property='IsChecked' Value='True'><Setter TargetName='ck' Property='Visibility' Value='Visible'/></Trigger>
      <Trigger Property='Icon' Value='{x:Null}'><Setter TargetName='ic' Property='Visibility' Value='Collapsed'/></Trigger>
      <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='bd' Property='Background' Value='#1F6FBF'/></Trigger>
    </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style x:Key='{x:Static MenuItem.SeparatorStyleKey}' TargetType='Separator'>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Border Height='1' Margin='8,5' Background='#33FFFFFF'/></ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='ToolTip'>
  <Setter Property='Foreground' Value='#F2F3F5'/><Setter Property='FontSize' Value='12'/><Setter Property='HasDropShadow' Value='False'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'>
    <Border CornerRadius='6' Padding='9,5' BorderThickness='1' BorderBrush='#40FFFFFF' Background='#E623252A'><ContentPresenter/></Border>
  </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='ScrollBar'>
  <Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
    <Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='3' Margin='2' Background='#66FFFFFF'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
  </ControlTemplate></Setter.Value></Setter>
</Style>
</ResourceDictionary>";
    }
}
