using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Security.Principal;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

class TahoeIdle {
    static BitmapImage Load(string path, int width){
        if(!File.Exists(path))return null;
        try{
            var im=new BitmapImage();
            im.BeginInit(); im.CacheOption=BitmapCacheOption.OnLoad;
            im.DecodePixelWidth=width; im.UriSource=new Uri(path); im.EndInit();im.Freeze();return im;
        }catch{return null;}
    }
    static TextBlock Label(string text,double size,FontWeight weight){
        return new TextBlock {Text=text,Foreground=Brushes.White,FontFamily=new FontFamily("Segoe UI"),
            FontSize=size,FontWeight=weight,HorizontalAlignment=HorizontalAlignment.Center,
            TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static Grid Face(double height,BitmapImage wallpaper,BitmapImage portrait){
        var root=new Grid{Background=Brushes.MidnightBlue,ClipToBounds=true};
        if(wallpaper!=null)root.Background=new ImageBrush(wallpaper){Stretch=Stretch.UniformToFill};
        var shade=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(55,3,6,18),0));
        shade.GradientStops.Add(new GradientStop(Colors.Transparent,.5));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(136,3,6,18),1));
        root.Children.Add(new Border{Background=shade});
        var top=new StackPanel{VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,height*.09,0,0)};
        var date=Label("",24,FontWeights.SemiBold);
        var clock=Label("",Math.Min(152,height*.164),FontWeights.SemiBold);
        clock.Margin=new Thickness(0,-height*.032,0,0);
        clock.Opacity=.93;
        top.Children.Add(date);top.Children.Add(clock);
        root.Children.Add(top);
        var timer=new DispatcherTimer();
        Action tick=()=>{
            var now=DateTime.Now;
            date.Text=now.ToString("dddd, MMMM d");
            clock.Text=now.ToString("h:mm");
            timer.Interval=TimeSpan.FromMilliseconds(60025-now.Second*1000-now.Millisecond);
        };
        timer.Tick+=delegate{tick();};tick();timer.Start();
        var bottom=new StackPanel{VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(16,0,16,height*.065)};
        var avatar=new Border{Width=66,Height=66,CornerRadius=new CornerRadius(33),BorderThickness=new Thickness(1.5),
            BorderBrush=new SolidColorBrush(Color.FromArgb(152,255,255,255)),Background=new SolidColorBrush(Color.FromRgb(73,110,197))};
        if(portrait!=null) avatar.Background=new ImageBrush(portrait){Stretch=Stretch.UniformToFill};
        else avatar.Child=Label(Environment.UserName.Substring(0,1).ToUpperInvariant(),36,FontWeights.Medium);
        bottom.Children.Add(avatar);
        var name=Label(Environment.UserName,18,FontWeights.SemiBold);name.Margin=new Thickness(0,8,0,6);
        bottom.Children.Add(name);
        var hint=Label("Press any key to sign in",13,FontWeights.Medium);hint.Opacity=.87;
        bottom.Children.Add(hint);root.Children.Add(bottom);
        return root;
    }
    [STAThread] static void Main(string[] args){
        string mode=args.Length==0?"/c":args[0].ToLowerInvariant();
        if(mode.StartsWith("/c")){MessageBox.Show("Tahoe Idle uses the Windows account name and picture. Set the wait time in Windows Screen Saver Settings.","Tahoe Idle");return;}
        if(mode!="/s" && mode!="/sample") return;
        var app=new Application();
        var picture=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\"+WindowsIdentity.GetCurrent().User.Value,"Image192",null) as string;
        var portrait=Load(picture,160);
        var paper=Load(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Windows\Themes\TranscodedWallpaper"),Math.Max(1600,Forms.Screen.PrimaryScreen.Bounds.Width));
        if(mode=="/sample"){
            var face=Face(768,paper,portrait);
            face.Measure(new Size(1366,768));face.Arrange(new Rect(0,0,1366,768));face.UpdateLayout();
            var image=new RenderTargetBitmap(1366,768,96,96,PixelFormats.Pbgra32);image.Render(face);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));
            using(var f=File.Create(args[1]))png.Save(f);return;
        }
        var start=Forms.Cursor.Position;
        var dpi=96f;using(var g=System.Drawing.Graphics.FromHwnd(IntPtr.Zero))dpi=g.DpiX;
        foreach(var screen in Forms.Screen.AllScreens){
            var r=screen.Bounds;double scale=96.0/dpi;
            var w=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Topmost=true,
                Cursor=Cursors.None,Left=r.Left*scale,Top=r.Top*scale,Width=r.Width*scale,Height=r.Height*scale,
                Content=Face(r.Height*scale,paper,portrait)};
            w.PreviewKeyDown+=delegate{app.Shutdown();};w.PreviewMouseDown+=delegate{app.Shutdown();};
            w.PreviewMouseWheel+=delegate{app.Shutdown();};
            w.PreviewMouseMove+=delegate{var p=Forms.Cursor.Position;if(Math.Abs(start.X-p.X)+Math.Abs(start.Y-p.Y)>6)app.Shutdown();};
            w.Show();
        }
        app.Run();
    }
}
