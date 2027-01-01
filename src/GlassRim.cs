using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace OpenDock
{
    // One scheduler for all visible surfaces. Only the worker reads the screen.
    sealed class GlassRim : Adorner
    {
        enum Kind { Window, Dock, Bar, Popup, Tile }
        static readonly List<GlassRim> visible=new List<GlassRim>();
        static readonly DispatcherTimer tick=new DispatcherTimer(DispatcherPriority.Background) {Interval=TimeSpan.FromMilliseconds(60)};
        static readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        static bool running;
        static readonly DependencyProperty Attached=DependencyProperty.RegisterAttached("Attached",typeof(bool),typeof(GlassRim));
        static GlassRim(){tick.Tick+=delegate{Update();};}

        readonly FrameworkElement body;
        readonly Kind kind;
        readonly Window owner;
        long next;
        int generation;
        Bounds measured;
        long movedAt;
        Frame frame;
        struct Bounds {
            public int X,Y,W,H,Radius,Lip,Scale,Depth;
            public System.Drawing.Rectangle Screen;
            public bool Same(Bounds b){
                return X==b.X && Y==b.Y && W==b.W && H==b.H && Radius==b.Radius && Scale==b.Scale;
            }
        }
        sealed class Frame {
            public Bounds Box;
            public BitmapSource[] Bands;
            public byte[][] Colors;
        }

        internal static void Attach(Window w)
        {
            w.Loaded+=delegate{Register(w.Content as FrameworkElement,Kind.Window);};
        }
        internal static void Dock(FrameworkElement body){Register(body,Kind.Dock);}
        internal static void Bar(FrameworkElement body){Register(body,Kind.Bar);}
        internal static void Panel(FrameworkElement body){Register(body,Kind.Popup);}
        internal static void Tile(FrameworkElement body){Register(body,Kind.Tile);}

        static void Register(FrameworkElement body,Kind kind)
        {
            if(body==null || (bool)body.GetValue(Attached))return;
            body.SetValue(Attached,true);
            GlassRim rim=null;
            Action add=()=>{
                var layer=AdornerLayer.GetAdornerLayer(body);
                if(layer==null || rim!=null)return;
                rim=new GlassRim(body,kind);
                layer.Add(rim);
                rim.Show(body.IsVisible);
            };
            body.Loaded+=delegate{add();};
            body.IsVisibleChanged+=delegate{if(rim!=null)rim.Show(body.IsVisible);};
            body.Unloaded+=delegate{
                if(rim==null)return;
                rim.Show(false);
                body.SizeChanged-=rim.Resized;
                if(rim.owner!=null)rim.owner.LocationChanged-=rim.Moved;
                var layer=VisualTreeHelper.GetParent(rim) as AdornerLayer;
                if(layer!=null)layer.Remove(rim);
                rim=null;
            };
            if(body.IsLoaded)add();
        }
        GlassRim(FrameworkElement element,Kind mode):base(element)
        {
            body=element;kind=mode;owner=Window.GetWindow(element);
            IsHitTestVisible=false;Focusable=false;
            body.SizeChanged+=Resized;
            if(owner!=null)owner.LocationChanged+=Moved;
        }
        void Resized(object sender,SizeChangedEventArgs e)
        {
            if(body is System.Windows.Shapes.Rectangle)InvalidateVisual();
            Moved(sender,e);
        }
        void Moved(object sender,EventArgs e)
        {
            if(frame==null || !body.IsVisible)return;
            // Wake once after the last move, without waiting for the idle interval.
            next=movedAt=clock.ElapsedMilliseconds+95;
        }
        void Show(bool on)
        {
            generation++;
            visible.Remove(this);
            frame=null;movedAt=0;measured=new Bounds();InvalidateVisual();
            if(on){
                next=clock.ElapsedMilliseconds;
                visible.Add(this);tick.Start();
            }else if(visible.Count==0)tick.Stop();
        }

        bool MeasureBox(out Bounds b)
        {
            b=new Bounds();
            if(!body.IsLoaded || !body.IsVisible || PresentationSource.FromVisual(body)==null ||
                (owner!=null && owner.WindowState==WindowState.Minimized))return false;
            b.W=(int)Math.Round(body.ActualWidth);b.H=(int)Math.Round(body.ActualHeight);
            if(b.W<18 || b.H<18 || b.W>16000 || b.H>16000)return false;
            var origin=body.PointToScreen(new Point());
            b.X=(int)Math.Round(origin.X);b.Y=(int)Math.Round(origin.Y);
            double dpi=VisualTreeHelper.GetDpi(body).DpiScaleX;
            b.Scale=(int)Math.Round(dpi*100);
            int width=(int)Math.Round(b.W*dpi),height=(int)Math.Round(b.H*dpi);
            var border=body as System.Windows.Controls.Border;
            int radius=border==null?0:(int)Math.Round(border.CornerRadius.TopLeft);
            var shape=body as System.Windows.Shapes.Rectangle;
            if(shape!=null)radius=(int)Math.Round(shape.RadiusX);
            if(kind==Kind.Window)radius=owner!=null && owner.WindowState==WindowState.Maximized?0:Settings.WindowCorner;
            int limit=(Math.Min(b.W,b.H)-2)/2;
            b.Lip=Math.Min(limit,kind==Kind.Bar?3:kind==Kind.Window?14:kind==Kind.Dock?8:6);
            b.Radius=Math.Min(40,Math.Min(radius,limit));
            b.Depth=Math.Max(b.Lip,b.Radius);
            b.Screen=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(b.X+width/2,b.Y+height/2)).Bounds;
            var intersection=System.Drawing.Rectangle.Intersect(b.Screen,new System.Drawing.Rectangle(b.X,b.Y,width,height));
            return intersection.Width>=width*.75 && intersection.Height>=height*.75;
        }

        // Adjacent Control Center tiles share one low-resolution read instead
        // of four separate screen calls for every small tile.
        sealed class TileSheet
        {
            readonly int x,y,w,h,sw,sh;
            byte[] pixels;
            public TileSheet(Window panel)
            {
                var pt=panel.PointToScreen(new Point());
                double scale=VisualTreeHelper.GetDpi(panel).DpiScaleX;
                x=(int)pt.X;y=(int)pt.Y;
                w=Math.Max(1,(int)(panel.ActualWidth*scale));h=Math.Max(1,(int)(panel.ActualHeight*scale));
                sw=Math.Max(1,w/3);sh=Math.Max(1,h/3);
            }
            public byte[] Strip(int left,int top,int width,int height,int cols,int rows)
            {
                if(pixels==null)pixels=Icons.CaptureScaled(x,y,w,h,sw,sh);
                if(pixels==null)return null;
                var result=new byte[cols*rows*4];
                for(int j=0;j<rows;j++){
                    int sy=Math.Max(0,Math.Min(sh-1,(top-y+j*height/rows)*sh/h));
                    for(int i=0;i<cols;i++){
                        int sx=Math.Max(0,Math.Min(sw-1,(left-x+i*width/cols)*sw/w));
                        int src=4*(sy*sw+sx),dest=4*(j*cols+i);
                        result[dest]=pixels[src];result[dest+1]=pixels[src+1];result[dest+2]=pixels[src+2];
                    }
                }
                return result;
            }
        }

        internal static byte Smooth(byte before,byte value)
        {
            int delta=value-before;
            if(Math.Abs(delta)<=5)return before;
            return (byte)(before+Math.Max(-42,Math.Min(42,(int)Math.Round(delta*.48))));
        }

        static async void Update()
        {
            if(running || WindowFx.Busy || visible.Count==0)return;
            running=true;
            try{
                long now=clock.ElapsedMilliseconds;
                bool enabled=Settings.LiveGlass && !SystemParameters.HighContrast;
                if(enabled && !visible.Exists(r=>now>=r.next))return;
                var sheets=new Dictionary<Window,TileSheet>();
                var work=new List<Action>();
                var apply=new List<Action>();
                foreach(var rim in visible.ToArray()){
                    if(!enabled){
                        if(rim.frame!=null){rim.frame=null;rim.InvalidateVisual();}
                        continue;
                    }
                    if(now<rim.next)continue;
                    Bounds box;
                    if(!rim.MeasureBox(out box)){rim.next=now+180;continue;}
                    // The existing images follow the adorner during motion. Sampling
                    // transient geometry wastes a readback and can never pass the stale-frame check.
                    var old=rim.frame;
                    if(!box.Same(rim.measured)){
                        rim.measured=box;
                        if(old!=null && rim.movedAt==0)rim.movedAt=now+65;
                    }
                    if(now<rim.movedAt){rim.next=rim.movedAt;continue;}
                    rim.movedAt=0;
                    TileSheet sheet=null;
                    if(rim.kind==Kind.Tile && rim.owner!=null){
                        if(!sheets.TryGetValue(rim.owner,out sheet))sheets[rim.owner]=sheet=new TileSheet(rim.owner);
                    }
                    int token=rim.generation;
                    Frame result=null;
                    work.Add(()=>{result=RenderFrame(box,old,sheet);});
                    apply.Add(()=>{
                        if(token!=rim.generation || !Settings.LiveGlass)return;
                        Bounds current;
                        long finished=clock.ElapsedMilliseconds;
                        if(rim.movedAt>0)return;
                        if(result!=null && (!rim.MeasureBox(out current)||!box.Same(current))){
                            rim.measured=current;rim.next=finished+80;return;
                        }
                        if(result!=null){rim.frame=result;rim.InvalidateVisual();}
                        // Budget from completion, so a slow capture never queues an immediate retry.
                        int idle=rim.kind==Kind.Window?235:rim.kind==Kind.Dock?520:rim.kind==Kind.Bar?900:1250;
                        bool passive=rim.kind==Kind.Window && rim.owner!=null && !rim.owner.IsActive;
                        if(passive)idle=1350;
                        int active=rim.kind==Kind.Tile?650:rim.kind==Kind.Popup?310:rim.kind==Kind.Bar?285:rim.kind==Kind.Window?68:140;
                        int interval=result==null?idle:passive?600:old==null?Math.Min(idle,360):active;
                        rim.next=finished+(Sys.Conserve ? Math.Max(450,interval) : interval);
                    });
                }
                if(work.Count==0)return;
                await Task.Run(()=>{foreach(var job in work)job();});
                if(!WindowFx.Busy)foreach(var finish in apply)finish();
            }catch(Exception ex){App.Log(ex);}
            finally{running=false;}
        }

        // Sample a narrow exterior band. At a display boundary use only the
        // available pixels; a missing side inherits the closest exposed ends.
        static Frame RenderFrame(Bounds box,Frame old,TileSheet sheet)
        {
            int w=box.W,h=box.H;
            double k=box.Scale/100.0;
            int width=(int)Math.Round(w*k),height=(int)Math.Round(h*k);
            // Preserve ten distinct samples through the lens, including the
            // reversed outer reflection. Use a 30-DIP source for the 14-DIP rim.
            int reach=Math.Max(4,(int)Math.Round((box.Lip==14?30:box.Lip*2)*k));
            int step=box.Lip>=8?3:5;
            const int rows=10, stride=rows*3;
            var colors=new byte[4][];
            bool changed=old==null || !old.Box.Same(box);
            for(int side=0;side<4;side++){
                bool vert=side>=2,far=(side&1)!=0;
                int len=vert?h:w,count=(len+step-1)/step;
                int start=vert?box.X:box.Y,end=start+(vert?width:height);
                int space=far?(vert?box.Screen.Right:box.Screen.Bottom)-end:start-(vert?box.Screen.Left:box.Screen.Top);
                int extent=Math.Min(reach,space-1);
                if(extent<2){
                    if(old!=null && old.Colors[side]!=null && old.Colors[side].Length==count*stride){
                        var last=old.Colors[side];
                        var fade=colors[side]=new byte[last.Length];
                        for(int j=0;j<last.Length;j++){
                            fade[j]=Smooth(last[j],64);
                            if(fade[j]!=last[j])changed=true;
                        }
                    }
                    continue;
                }
                int pos=far?end+1:start-extent-1;
                int lo=Math.Max(vert?box.Y:box.X,vert?box.Screen.Top:box.Screen.Left);
                int hi=Math.Min(vert?box.Y+height:box.X+width,vert?box.Screen.Bottom:box.Screen.Right);
                var raw=sheet==null
                    ? Icons.CaptureScaled(vert?pos:lo,vert?lo:pos,vert?extent:hi-lo,vert?hi-lo:extent,vert?rows:count,vert?count:rows)
                    : sheet.Strip(vert?pos:lo,vert?lo:pos,vert?extent:hi-lo,vert?hi-lo:extent,vert?rows:count,vert?count:rows);
                if(raw==null)return null;
                var strip=colors[side]=new byte[count*stride];
                var prior=old==null?null:old.Colors[side];
                if(prior==null || prior.Length!=strip.Length)changed=true;
                int previousCount=prior==null?0:prior.Length/stride;
                for(int u=0;u<count;u++)for(int v=0;v<rows;v++){
                    int row=far?v:rows-1-v;
                    int src=(vert?u*rows+row:row*count+u)*4;
                    for(int c=0;c<3;c++){
                        int dest=u*stride+v*3+c;
                        byte value=raw[src+c];
                        if(prior!=null){
                            int offset=previousCount==count?dest:(u*previousCount/count)*stride+v*3+c;
                            value=Smooth(prior[offset],value);
                            if(value!=prior[offset])changed=true;
                        }
                        strip[dest]=value;
                    }
                }
            }
            if(!changed)return null;
            var strips=new byte[4][];
            for(int side=0;side<4;side++){
                int length=side>=2?h:w;
                var input=colors[side]??colors[side^1];
                int count=input==null?0:input.Length/stride;
                var strip=strips[side]=new byte[length*stride];
                for(int u=0;u<length;u++){
                    int a=Math.Min(count-1,u/step),b=Math.Min(count-1,a+1),mix=u%step;
                    for(int channel=0;channel<stride;channel++)
                        strip[u*stride+channel]=input==null?(byte)64:(byte)((input[a*stride+channel]*(step-mix)+input[b*stride+channel]*mix)/step);
                }
            }
            var images=new BitmapSource[4];
            for(int i=0;i<4;i++)images[i]=Band(i,strips,w,h,box.Depth,box.Radius,box.Lip);
            return new Frame{Box=box,Bands=images,Colors=colors};
        }

        static BitmapSource Band(int side,byte[][] strips,int w,int h,int d,int radius,int Lip)
        {
            bool vertical=side>=2;
            int bw=vertical?d:w,bh=vertical?h-2*d:d;
            int ox=side==3?w-d:0,oy=vertical?d:side==1?h-d:0;
            var pixels=new byte[bw*bh*4];
            // Straight stretches have one optical profile per row. Do the
            // more expensive two-axis refraction only in the corner squares.
            var strip=strips[side];
            int length=vertical?bh:w-2*d;
            for(int line=0;line<Lip;line++){
                double dist=line+.5,t=1-dist/Lip,bend=t*t*8.95;
                double peak=(dist-1.1)/.88;
                double glint=Math.Exp(-peak*peak)*(.22+.56*(vertical?.82:.57));
                double reflect=.16+.55*t*t*t*t*t;
                int offset=(side&1)==0?line:d-1-line;
                int start=vertical?offset*4:(offset*w+d)*4,step=vertical?d*4:4;
                byte alpha=(byte)((Lip<=3?165:Lip<8?216:255)*Math.Min(1,.82*t*t+.15*t+glint*.28));
                for(int c=0;c<3;c++){
                    double z=Math.Min(9,Math.Max(0,bend+(c-1)*.36*t));
                    int a=(int)z,b=Math.Min(9,a+1);
                    double f=z-a,baseLight=glint*255,k=(1-glint)*1.14;
                    double ka=k*(1-reflect)*(1-f),kb=k*(1-reflect)*f,kr=k*reflect;
                    int p=d*30+c, o=start+c;
                    for(int u=0;u<length;u++,p+=30,o+=step){
                        double value=baseLight+ka*strip[p+a*3]+kb*strip[p+b*3]+kr*strip[p+(9-a)*3];
                        pixels[o]=(byte)Math.Min(255,value);
                        if(c==0)pixels[o+3]=alpha;
                    }
                }
            }
            for(int line=0;!vertical && line<d;line++)for(int corner=0;corner<2*d;corner++){
                int along=corner<d?corner:w-2*d+corner;
                int i=along,j=line;
                double x=ox+i+.5,y=oy+j+.5;
                double dx=Math.Min(x,w-x),dy=Math.Min(y,h-y);
                if(Math.Min(dx,dy)>Lip && (dx>radius || dy>radius))continue;
                double nx=Math.Max(0,radius-dx),ny=Math.Max(0,radius-dy);
                double len=Math.Sqrt(nx*nx+ny*ny);
                double dist=len>0?radius-len:Math.Min(dx,dy);
                if(dist<0 || dist>=Lip)continue;
                if(len>0){nx/=len;ny/=len;}else{nx=dx<dy?1:0;ny=1-nx;}
                nx*=x<w/2?-1:1; ny*=y<h/2?-1:1;
                double t=1-dist/Lip;
                // Curvature compresses a wide colour strip into the lip.
                // Reverse the depth for the reflection at the outer surface.
                double bend=t*t*8.95;
                int u=Math.Max(0,Math.Min(w-1,(int)(x+nx*(dist+bend*2))));
                int v=Math.Max(0,Math.Min(h-1,(int)(y+ny*(dist+bend*2))));
                var horizontal=strips[ny<0?0:1];var lateral=strips[nx<0?2:3];
                double light=Math.Abs(nx*.82+ny*.57);
                double peak=(dist-1.1)/.88;
                double glint=Math.Exp(-peak*peak)*(.22+.56*light);
                double reflect=.16+.55*t*t*t*t*t;
                int o=(j*bw+i)*4;
                for(int c=0;c<3;c++){
                    double z=Math.Min(9,Math.Max(0,bend+(c-1)*.36*t));
                    int a=(int)z,b=Math.Min(9,a+1);
                    double f=z-a;
                    int m=u*30+c,n=v*30+c;
                    double refracted=ny*ny*(horizontal[m+a*3]*(1-f)+horizontal[m+b*3]*f)
                        +nx*nx*(lateral[n+a*3]*(1-f)+lateral[n+b*3]*f);
                    double reflected=ny*ny*horizontal[m+(9-a)*3]+nx*nx*lateral[n+(9-a)*3];
                    double color=(refracted*(1-reflect)+reflected*reflect)*1.14;
                    pixels[o+c]=(byte)Math.Min(255,color*(1-glint)+255*glint);
                }
                pixels[o+3]=(byte)((Lip<=3?165:Lip<8?216:255)*Math.Min(1,.82*t*t+.15*t+glint*.28));
            }
            var img=BitmapSource.Create(bw,bh,96,96,PixelFormats.Bgra32,null,pixels,bw*4);
            img.Freeze();return img;
        }

        static readonly Pen movingEdge = CreateEdge();
        static Pen CreateEdge()
        {
            var pen=new Pen(new SolidColorBrush(Color.FromArgb(88,255,255,255)),1);
            pen.Freeze();
            return pen;
        }

        protected override void OnRender(DrawingContext dc)
        {
            if(!Settings.LiveGlass || SystemParameters.HighContrast)return;
            double w=ActualWidth,h=ActualHeight;
            if(w<2 || h<2)return;
            var shape=body as System.Windows.Shapes.Rectangle;
            if(shape!=null)
            {
                // The island can change both radius and aspect ratio before the worker
                // finishes. Stretching the previous strips would draw square corners.
                double rx=Math.Min(w/2,shape.RadiusX),ry=Math.Min(h/2,shape.RadiusY);
                if(frame==null || frame.Box.W!=Math.Round(w) || frame.Box.H!=Math.Round(h) ||
                    Math.Abs(frame.Box.Radius-rx)>1.1 || Math.Abs(frame.Box.Radius-ry)>1.1)
                {
                    dc.DrawRoundedRectangle(null,movingEdge,new Rect(.5,.5,w-1,h-1),
                        Math.Max(0,rx-.5),Math.Max(0,ry-.5));
                    return;
                }
                dc.PushClip(new RectangleGeometry(new Rect(0,0,w,h),rx,ry));
            }
            if(frame!=null && frame.Bands!=null)DrawBands(dc,frame.Bands,w,h,frame.Box.Depth);
            if(shape!=null)dc.Pop();
        }

        static void DrawBands(DrawingContext dc,BitmapSource[] bands,double w,double h,double d)
        {
            if(w<2*d || h<2*d)return;
            dc.DrawImage(bands[0],new Rect(0,0,w,d));
            dc.DrawImage(bands[1],new Rect(0,h-d,w,d));
            dc.DrawImage(bands[2],new Rect(0,d,d,h-2*d));
            dc.DrawImage(bands[3],new Rect(w-d,d,d,h-2*d));
        }
    }
}
