using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Media;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("趴趴小狗")]
[assembly: System.Reflection.AssemblyDescription("可与 KuroCat 联动的 Windows 小狗桌宠")]
[assembly: System.Reflection.AssemblyProduct("趴趴小狗")]
[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        bool owns;
        using (var mutex = new Mutex(true, @"Local\Papapup.DesktopPet", out owns))
        {
            if (!owns) return;
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { Application.Run(new Pet()); }
            catch (Exception error)
            {
                MessageBox.Show("小狗启动失败。\n" + error.Message, "趴趴小狗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}

internal sealed class Pet : Form
{
    private const int W = 435;
    private const int H = 313;
    private const int SpriteX = 12;
    private const int SpriteY = 25;
    private const int SpriteW = 366;
    private const int SpriteH = 274;
    private readonly int[] texture = new int[SpriteW * SpriteH];
    private const int TailW = 46;
    private const int TailH = 96;
    private readonly int[] cleanTexture = new int[SpriteW * SpriteH];
    private readonly int[] tailTexture = new int[TailW * TailH];
    private readonly int[] frame = new int[W * H];
    private readonly SoundPlayer barkAudio;
    private readonly float[] chest = new float[W * H], head = new float[W * H],
        ears = new float[W * H], pawL = new float[W * H], pawR = new float[W * H],
        eyeY = new float[W * H], eyeWeight = new float[W * H];
    private readonly Clock animation = new Clock();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly NotifyIcon tray = new NotifyIcon();
    private readonly HashSet<int> held = new HashSet<int>();
    private readonly Native.KeyCallback keyboardCallback;
    private IntPtr keyboardHook;
    private readonly string prefs = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "PapaPup", "preferences.txt");
    private readonly KuroSource kuro;
    private IntPtr memoryDc, dib, dibBits, previous;
    private Bitmap canvas;
    private Point? press;
    private Point origin;
    private bool moving;
    private bool keyResponse = true;
    private bool barkSound = true;
    private bool useKuro;
    private bool lockedPrivacy;
    private bool connected;
    private bool keyboardVisible;
    private int kuroPort = 27421;
    private readonly ToolStripMenuItem keys, link, pin, keyboard, sound, chooseDog, markDog, removeDog;
    private DogProfile activeDog;
    private AvatarMotion avatar;
    private PointF? CurrentSwab { get {return avatar==null ? new PointF(180,160) : avatar.Mouth;} }

    internal Pet()
    {
        Text = "趴趴小狗";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(W, H);
        TopMost = true;
        DoubleBuffered = false;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        LoadPreferences();
        keyboardCallback=OnKeyboard;
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        if (!Screen.FromRectangle(Bounds).WorkingArea.IntersectsWith(Bounds) || Location == Point.Empty)
                    {
            Location = new Point(screen.Right - W - 12, screen.Bottom - H - 12);
            var kuroWindow=Native.FindWindow(null,"KuroCat");
            Native.Rect kuroBox;
            if (kuroWindow!=IntPtr.Zero && Native.IsWindowVisible(kuroWindow)
                && Native.GetWindowRect(kuroWindow,out kuroBox)
                && Bounds.IntersectsWith(Rectangle.FromLTRB(kuroBox.Left,kuroBox.Top,kuroBox.Right,kuroBox.Bottom))
                && kuroBox.Left-W-12>=screen.Left)
                Left=kuroBox.Left-W-12;
        }
        else
        {
            var area=Screen.FromRectangle(Bounds).WorkingArea;
            Location=new Point(Math.Max(area.Left,Math.Min(Left,area.Right-W)),
                Math.Max(area.Top,Math.Min(Top,area.Bottom-H)));
        }
        LoadTexture("dog.png", texture, SpriteW, SpriteH, null);
        LoadTexture("dog-clean.png", cleanTexture, SpriteW, SpriteH, null);
        BlendCleanPatch();
        LoadTexture("tail.png", tailTexture, TailW, TailH, new Rectangle(200, 28, 645, 1500));
        barkAudio = new SoundPlayer(typeof(Pet).Assembly.GetManifestResourceStream("bark.wav"));
        barkAudio.Load();
        BuildFields();
        try { SetDog(DogProfiles.Active(),false); }
        catch (Exception error) { Trace.TraceWarning(error.Message); }

        kuro = new KuroSource(KuroEvent);
        menu.Items.Add("从照片制作桌宠…", null, (s,e) => ImportDog());
        chooseDog=(ToolStripMenuItem)menu.Items.Add("切换桌宠");
        chooseDog.DropDownOpening += (s,e)=>UpdateDogList();
        markDog=(ToolStripMenuItem)menu.Items.Add("调整当前桌宠的动作…",null,(s,e)=>EditCurrentDog());
        removeDog=(ToolStripMenuItem)menu.Items.Add("从列表移除当前桌宠…",null,(s,e)=>RemoveCurrentDog());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("摸摸桌宠", null, (s,e) => animation.Pet());
        menu.Items.Add("播放打字动画", null, (s,e) => animation.Demo());
        menu.Items.Add(new ToolStripSeparator());
        sound = (ToolStripMenuItem) menu.Items.Add("汪汪声", null, (s,e) => {
            barkSound = !barkSound;
            if (!barkSound) barkAudio.Stop();
            RefreshMenu(); SavePreferences();
        });
        keys = (ToolStripMenuItem) menu.Items.Add("键盘联动", null, (s,e) => {
            keyResponse = !keyResponse; SyncKeyboard(); RefreshMenu(); SavePreferences();
        });
        keyboard = (ToolStripMenuItem) menu.Items.Add("常驻小键盘", null, (s,e) => {
            keyboardVisible = !keyboardVisible; RefreshMenu(); SavePreferences();
        });
        pin = (ToolStripMenuItem) menu.Items.Add("窗口置顶", null, (s,e) => {
            TopMost = !TopMost; RefreshMenu(); SavePreferences();
        });
        link = (ToolStripMenuItem) menu.Items.Add("", null, (s,e) => {
            useKuro = !useKuro; SetSource(); SavePreferences();
        });
        menu.Items.Add("设置 KuroCat 端口…", null, (s,e) => EditPort());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出桌宠", null, (s,e) => Close());
        tray.Icon = Icon;
        tray.Text = "趴趴小狗";
        tray.ContextMenuStrip = menu;
        tray.DoubleClick += (s,e) => animation.Pet();
        tray.Visible = true;
        timer.Interval = 33;
        timer.Tick += (s,e) => DrawFrame();
        Shown += (s,e) => { SetSource(); DrawFrame(); timer.Start(); };
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--demo") >= 0)
            Shown += (s,e) => animation.Demo();
        RefreshMenu();
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x08080080; return p; }
    }

    private static void LoadTexture(string name, int[] pixelsOut, int width, int height, Rectangle? source)
    {
        using (var stream = typeof(Pet).Assembly.GetManifestResourceStream(name))
        using (var original = Image.FromStream(stream))
        using (var copy = new Bitmap(width, height, PixelFormat.Format32bppPArgb))
        {
            using (var g = Graphics.FromImage(copy))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                Rectangle rect = source ?? new Rectangle(0, 0, original.Width, original.Height);
                g.DrawImage(original, new Rectangle(0, 0, width, height), rect, GraphicsUnit.Pixel);
            }
            var pixels = copy.LockBits(new Rectangle(0,0,width,height), ImageLockMode.ReadOnly,
                PixelFormat.Format32bppPArgb);
            for (int y = 0; y < height; y++)
                Marshal.Copy(IntPtr.Add(pixels.Scan0, pixels.Stride * y), pixelsOut, y * width, width);
            copy.UnlockBits(pixels);
        }
    }

    private static float SwabDistance(float x,float y,float ax,float ay)
    {
        const float dx=47, dy=17;
        float along=(x-ax)*dx+(y-ay)*dy;
        along=Math.Max(0,Math.Min(1,along/(dx*dx+dy*dy)));
        float u=x-(ax+dx*along), v=y-(ay+dy*along);
        return (float)Math.Sqrt(u*u+v*v);
    }
    private void BlendCleanPatch()
    {
        // The pose sheet differs only around the prop. Blend a narrow strip into the original.
        for (int y=0; y<SpriteH; y++)
        for (int x=0; x<SpriteW; x++)
        {
            float distance=SwabDistance(x+SpriteX,y+SpriteY,180,160);
            int weight=(int)(16*Math.Max(0,Math.Min(1,(10-distance)/5)));
            int i=y*SpriteW+x;
            cleanTexture[i]=Blend4(texture[i],cleanTexture[i],0,0,weight,0);
        }
    }

    private static float Near(float x, float y, float cx, float cy, float rx, float ry)
    {
        float a = (x-cx)/rx, b = (y-cy)/ry;
        float r = a*a+b*b;
        return r >= 1 ? 0 : (1-r)*(1-r)*(1+2*r);
    }

    private void BuildFields()
    {
        for (int y=0; y<H; y++)
        for (int x=0; x<W; x++)
        {
            int i = y*W + x;
            float u = (x-SpriteX)/(float)SpriteW, v = (y-SpriteY)/(float)SpriteH;
            chest[i] = Near(u,v,.64f,.58f,.60f,.61f);
            head[i] = Near(u,v,.39f,.26f,.31f,.43f);
            ears[i] = Near(u,v,.20f,.09f,.14f,.18f) - Near(u,v,.58f,.08f,.13f,.18f);
            pawL[i] = Near(u,v,.12f,.87f,.21f,.21f);
            pawR[i] = Near(u,v,.44f,.92f,.18f,.19f);
            float eyeX = u < .416f ? .349f : .484f;
            float delta = (v-(u < .416f ? .301f : .288f))*SpriteH;
            if (Math.Abs(delta) < 15f)
            {
                eyeY[i] = delta;
                float horizontal = Math.Abs(u-eyeX)/.056f;
                eyeWeight[i] = Math.Max(0, 1-horizontal*horizontal);
            }
        }
    }

    internal static int Blend4(int a, int b, int c, int d, int fx, int fy)
    {
        uint p=(uint)a, q=(uint)b, r=(uint)c, s=(uint)d;
        uint x=(uint)fx, y=(uint)fy;
        uint p0=(16-x)*(16-y), p1=x*(16-y), p2=(16-x)*y, p3=x*y;
        uint rb=(((p&0x00ff00ff)*p0+(q&0x00ff00ff)*p1+(r&0x00ff00ff)*p2+(s&0x00ff00ff)*p3)>>8)&0x00ff00ff;
        uint ga=((((p>>8)&0x00ff00ff)*p0+((q>>8)&0x00ff00ff)*p1+((r>>8)&0x00ff00ff)*p2+((s>>8)&0x00ff00ff)*p3))&0xff00ff00;
        return (int)(rb|ga);
    }

    private void DrawFrame()
    {
        if (memoryDc == IntPtr.Zero)
        {
            memoryDc = Native.CreateCompatibleDC(IntPtr.Zero);
            var info = new Native.BitmapInfo { HeaderSize = 40, Width=W, Height=-H, Planes=1, BitCount=32 };
            dib = Native.CreateDIBSection(memoryDc, ref info, 0, out dibBits, IntPtr.Zero, 0);
            if (memoryDc == IntPtr.Zero || dib == IntPtr.Zero || dibBits == IntPtr.Zero)
                throw new InvalidOperationException("Windows 无法创建桌宠画布。");
            previous = Native.SelectObject(memoryDc, dib);
            canvas = new Bitmap(W,H,W*4,PixelFormat.Format32bppPArgb,dibBits);
        }
        animation.Advance();
        if (animation.TakeBarkCue() && barkSound)
        {
            try { barkAudio.Play(); }
            catch (InvalidOperationException) { }
        }
        if(avatar!=null) avatar.Render(frame,animation,lockedPrivacy);
        else RenderOriginal();
        Marshal.Copy(frame,0,dibBits,frame.Length);
        DrawDetails();
        var pt = new Native.Point(Left,Top);
        var size = new Native.Point(W,H);
        var zero = new Native.Point(0,0);
        var blend = new Native.Blend { Alpha=255, Format=1 };
        Native.UpdateLayeredWindow(Handle,IntPtr.Zero,ref pt,ref size,memoryDc,ref zero,0,ref blend,2);
    }

    private void RenderOriginal()
    {
        int[] sprite = animation.SwabOut ? cleanTexture : texture;
        float blink = Math.Max(animation.Blink, lockedPrivacy ? .95f : 0);
        for (int y=0; y<H; y++)
        for (int x=0; x<W; x++)
        {
            int i=y*W+x;
            float px=x-SpriteX, py=y-SpriteY;
            float turn=head[i]*animation.Tilt;
            float sx=px+turn*(py-71)+animation.Ears*ears[i];
            float sy=py-turn*(px-143)-animation.Breath*chest[i]
                + animation.Left*pawL[i] + animation.Right*pawR[i];
            if (blink > 0 && eyeWeight[i] > 0)
            {
                const float inner=7f, outer=15f;
                float height = Math.Abs(eyeY[i]);
                float closed = inner*(1-.88f*blink*eyeWeight[i]);
                float mapped = height < closed ? height*inner/closed
                    : inner+(height-closed)*(outer-inner)/(outer-closed);
                sy += (mapped-height)*(eyeY[i]<0 ? -1 : 1);
            }
            int ix=(int)sx, iy=(int)sy;
            if (sx < 0 || sy < 0 || ix >= SpriteW-1 || iy >= SpriteH-1) { frame[i]=0; continue; }
            int offset=iy*SpriteW+ix;
            frame[i]=Blend4(sprite[offset], sprite[offset+1], sprite[offset+SpriteW], sprite[offset+SpriteW+1],
                (int)((sx-ix)*16), (int)((sy-iy)*16));
        }
        DrawTailBehindDog();
    }

    private void DrawTailBehindDog()
    {
        const int pivotX=355, pivotY=182;
        float cos=(float)Math.Cos(animation.Tail), sin=(float)Math.Sin(animation.Tail);
        for (int y=77; y<=207; y++)
        for (int x=316; x<W; x++)
        {
            int i=y*W+x;
            uint front=(uint)frame[i];
            uint uncovered=255-(front>>24);
            if (uncovered==0) continue;
            float dx=x-pivotX, dy=y-pivotY;
            float u=cos*dx+sin*dy+24;
            float v=-sin*dx+cos*dy+86;
            int tx=(int)u, ty=(int)v;
            if (u<0 || v<0 || tx>=TailW-1 || ty>=TailH-1) continue;
            int j=ty*TailW+tx;
            uint tail=(uint)Blend4(tailTexture[j],tailTexture[j+1],tailTexture[j+TailW],tailTexture[j+TailW+1],
                (int)((u-tx)*16),(int)((v-ty)*16));
            if ((tail>>24)==0) continue;
            uint rb=(((tail&0x00ff00ff)*uncovered+0x00800080)>>8)&0x00ff00ff;
            uint ga=((((tail>>8)&0x00ff00ff)*uncovered+0x00800080))&0xff00ff00;
            frame[i]=(int)(front+rb+ga);
        }
    }

    private void DrawDetails()
    {
        float alpha = keyboardVisible ? 1 : animation.Keyboard;
        float pet = animation.Heart;
        var swab=CurrentSwab;
        if (alpha<=0 && (pet<=0 || pet>=1) && !(swab.HasValue && (animation.SwabOut || avatar!=null))) return;
        using (var g=Graphics.FromImage(canvas))
        {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            if (alpha > 0)
            {
                // The narrow top row overlaps only the tips of the extended paws.
                float keyX=avatar==null ? 45 : avatar.KeyboardX;
                Fill(g, keyX, 279, 164, 27, 7, "#514139", alpha);
                Fill(g, keyX, 277, 164, 25, 7, "#aa8e7a", alpha);
                for (int y=0; y<2; y++)
                for (int x=0; x<10; x++)
                {
                    bool press = y==0 && ((x==1 && animation.Left>3) || (x==7 && animation.Right>3));
                    Fill(g, keyX+6+x*15, 281+y*10+(press ? 2 : 0), 12, 7, 2, press ? "#ffb36f" : "#efe0c9", alpha);
                }
            }
            if (swab.HasValue && (animation.SwabOut || avatar!=null)) DrawSwab(g,swab.Value);
            if (animation.Jaw>.05f && swab.HasValue) DrawBarkMouth(g,swab.Value);
            if (pet>0 && pet<1)
            {
                PointF where=avatar==null ? new PointF(237,82) : avatar.Heart;
                float x=where.X+20*pet,y=where.Y-38*pet,a=Math.Min(1,Math.Min(pet*8,(1-pet)*1.8f));
                using (var path = new GraphicsPath())
                using (var brush = new SolidBrush(Color.FromArgb((int)(255*a),232,142,121)))
                {
                    path.AddBezier(x,y+7,x-12,y-1,x-6,y-9,x,y-3);
                    path.AddBezier(x,y-3,x+6,y-9,x+12,y-1,x,y+7);
                    g.FillPath(brush,path);
                }
            }
        }
    }
    private void DrawSwab(Graphics g,PointF anchor)
    {
        float age=animation.SwabAge;
        float landing=Math.Min(W-59,anchor.X+96);
        float x,y,angle;
        if(!animation.SwabOut)
        {
            x=anchor.X; y=anchor.Y; angle=19;
        }
        else if (age<0.69f)
        {
            float t=age/.69f;
            x=anchor.X+(landing-anchor.X-13)*t;
            y=anchor.Y+(293-anchor.Y)*t-(float)Math.Sin(t*Math.PI)*51;
            angle=19-11*t+82*(float)Math.Sin(t*Math.PI);
        }
        else if (age<2.37f)
        {
            float bounce=Math.Max(0,1-(age-.69f)/.29f);
            x=landing-13+Math.Min(1,(age-.69f)/.29f)*13;
            y=293-(float)Math.Sin(bounce*2*Math.PI)*bounce*8;
            angle=8+bounce*14*(float)Math.Sin(bounce*2*Math.PI);
        }
        else
        {
            float t=(age-2.37f)/.49f;
            x=landing+(anchor.X-landing)*t;
            y=293-(293-anchor.Y)*t-(float)Math.Sin(t*Math.PI)*32;
            angle=8+11*t;
        }
        GraphicsState state=g.Save();
        g.TranslateTransform(x,y);
        g.RotateTransform(angle);
        using (var shade=new Pen(Color.FromArgb(190,80,55,38),3.5f))
        using (var shaft=new Pen(Color.FromArgb(250,226,213,196),2.1f))
        using (var cotton=new SolidBrush(Color.FromArgb(255,249,238,220)))
        {
            shade.StartCap=shade.EndCap=LineCap.Round;
            shaft.StartCap=shaft.EndCap=LineCap.Round;
            g.DrawLine(shade,0,.5f,47,.5f);
            g.DrawLine(shaft,0,0,46,0);
            g.FillEllipse(cotton,44,-2.2f,7,4.4f);
            g.FillEllipse(cotton,-1,-1.6f,4.4f,3.2f);
        }
        g.Restore(state);
    }

    private void DrawBarkMouth(Graphics g,PointF anchor)
    {
        float jaw=animation.Jaw;
        float x=anchor.X-11-9*animation.Tilt,y=anchor.Y+4+animation.Breath*.16f;
        GraphicsState state=g.Save();
        g.TranslateTransform(x,y);
        g.RotateTransform(animation.Tilt*27);
        using (var mouthPath=new GraphicsPath())
        using (var dark=new SolidBrush(Color.FromArgb((int)(236*Math.Min(1,jaw*3)),44,29,24)))
        {
            float open=jaw*13;
            mouthPath.AddBezier(-13,0,-7,-1,6,-1,13,0);
            mouthPath.AddBezier(13,0,6,open,-8,open,-13,0);
            mouthPath.CloseFigure();
            g.FillPath(dark,mouthPath);
            if (jaw>.38f)
            {
                using (var tongue=new SolidBrush(Color.FromArgb((int)(160*jaw),172,91,73)))
                    g.FillEllipse(tongue,-4.5f,open*.42f,8.5f,open*.23f);
            }
        }
        g.Restore(state);
    }

    private static void Fill(Graphics g, float x,float y,float w,float h,float r,string color,float alpha)
    {
        using (var path = new GraphicsPath())
        using (var brush = new SolidBrush(Color.FromArgb((int)(255*alpha), ColorTranslator.FromHtml(color))))
        {
            float d=2*r;
            path.AddArc(x,y,d,d,180,90);
            path.AddArc(x+w-d,y,d,d,270,90);
            path.AddArc(x+w-d,y+h-d,d,d,0,90);
            path.AddArc(x,y+h-d,d,d,90,90);
            path.CloseFigure();
            g.FillPath(brush,path);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if(e.Button==MouseButtons.Left)
        { press=Cursor.Position; origin=Location; moving=false; Capture=true; }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!press.HasValue) return;
        Point current=Cursor.Position;
        int dx=current.X-press.Value.X, dy=current.Y-press.Value.Y;
        if (moving || Math.Abs(dx)+Math.Abs(dy)>6)
        { moving=true; Location=new Point(origin.X+dx,origin.Y+dy); }
    }
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button==MouseButtons.Right) { menu.Show(Cursor.Position); return; }
        if (e.Button!=MouseButtons.Left || !press.HasValue) return;
        if (moving) SavePreferences();
        else
        {
            var anchor=CurrentSwab;
            if(anchor.HasValue && !animation.SwabOut && SwabDistance(e.X,e.Y,anchor.Value.X,anchor.Value.Y)<8)
                animation.SpitSwab();
            else if (avatar!=null || (e.X>69 && e.X<238 && e.Y<170)) animation.Pet();
        }
        press=null; Capture=false;
    }

    private void SetSource()
    {
        held.Clear(); lockedPrivacy=false; connected=false;
        kuro.Reset(useKuro ? kuroPort : 0);
        SyncKeyboard();
        RefreshMenu();
    }
    private void SyncKeyboard()
    {
        held.Clear();
        if (keyResponse && !connected)
        {
            if (keyboardHook==IntPtr.Zero) keyboardHook=Native.ListenKeyboard(keyboardCallback);
            if (keyboardHook==IntPtr.Zero)
                tray.ShowBalloonTip(3500,"趴趴小狗","键盘联动暂时不可用。可使用右键菜单播放动画。",ToolTipIcon.Info);
        }
        else StopKeyboard();
    }
    private void StopKeyboard()
    {
        if (keyboardHook==IntPtr.Zero) return;
        Native.UnhookWindowsHookEx(keyboardHook);
        keyboardHook=IntPtr.Zero;
    }
    // Windows low-level event path adapted from KuroCat v5.1.3 input_hook.rs.
    // A transient pressed set tracks repeats without displaying, sending, or writing keys.
    private IntPtr OnKeyboard(int code,IntPtr message,IntPtr data)
    {
        if (code>=0)
        {
            long kind=message.ToInt64();
            int scan=Marshal.ReadInt32(data,4);
            int flags=Marshal.ReadInt32(data,8);
            int id=scan | ((flags & 1)<<16);
            if (kind==0x101 || kind==0x105) held.Remove(id);
            else if ((kind==0x100 || kind==0x104) && held.Add(id)) animation.Type();
        }
        return Native.CallNextHookEx(IntPtr.Zero,code,message,data);
    }

    private void KuroEvent(int source, KuroSignal signal)
    {
        try
        {
            if (!IsHandleCreated || IsDisposed) return;
            BeginInvoke((MethodInvoker)delegate {
                if (!useKuro || !kuro.IsCurrent(source)) return;
                if (signal==KuroSignal.Connected || signal==KuroSignal.Disconnected)
                {
                    connected=signal==KuroSignal.Connected;
                    SyncKeyboard();
                    lockedPrivacy=false;
                    RefreshMenu();
                }
                if (signal==KuroSignal.Private) lockedPrivacy=true;
                if (signal==KuroSignal.Public) lockedPrivacy=false;
                if (signal==KuroSignal.Key && keyResponse && !lockedPrivacy) animation.Type();
            });
        }
        catch (InvalidOperationException) { }
    }
    private void RefreshMenu()
    {
        keys.Checked=keyResponse; keyboard.Checked=keyboardVisible; pin.Checked=TopMost; sound.Checked=barkSound;
        removeDog.Enabled=activeDog!=null;
        markDog.Enabled=activeDog!=null && (activeDog.Style==MotionStyle.Legacy || activeDog.Style==MotionStyle.Animal);
        sound.Enabled=CurrentSwab.HasValue;
        link.Checked=useKuro;
        link.Text=connected ? "KuroCat 已连接" : useKuro ? "等待 KuroCat（独立模式可用）" : "连接 KuroCat";
        tray.Text=connected ? "趴趴小狗 · KuroCat 已连接" : "趴趴小狗";
    }
    private void UpdateDogList()
    {
        while (chooseDog.DropDownItems.Count>0)
        {
            var item=chooseDog.DropDownItems[0];
            chooseDog.DropDownItems.RemoveAt(0);
            item.Dispose();
        }
        AddDogChoice("自带的趴趴小狗",null);
        try {
            var list=DogProfiles.All();
            if(list.Count>0) chooseDog.DropDownItems.Add(new ToolStripSeparator());
            foreach(var dog in list) AddDogChoice(dog.Name,dog);
        } catch(Exception error) {
            chooseDog.DropDownItems.Add(new ToolStripMenuItem("无法读取桌宠列表") {Enabled=false});
            Trace.TraceWarning(error.Message);
        }
    }
    private void AddDogChoice(string label,DogProfile dog)
    {
        var item=new ToolStripMenuItem(label.Replace("&","&&")) {
            Checked=activeDog==null ? dog==null : dog!=null && dog.Id==activeDog.Id
        };
        item.Click += (s,e)=>RunProfileAction(()=>{SetDog(dog,true);RefreshMenu();});
        chooseDog.DropDownItems.Add(item);
    }
    private void SetDog(DogProfile dog,bool save)
    {
        AvatarMotion next=null;
        if(dog!=null)
            using(var image=DogProfiles.Open(dog))
                next=new AvatarMotion(image,DogProfiles.Markers(dog),W,H,dog.Style);
        if(save) DogProfiles.Select(dog);
        avatar=next;
        activeDog=dog;
        animation.ResetSwab();
    }
    private void ImportDog()
    {
        RunProfileAction(()=>{
            using(var picker=new OpenFileDialog {Title="选择人物、动物或植物的照片",Filter="照片 (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp",CheckFileExists=true})
            {
                if(picker.ShowDialog(this)!=DialogResult.OK) return;
                using(var original=DogPhoto.Open(picker.FileName))
                using(var dialog=new PetImport(original,Path.GetFileNameWithoutExtension(picker.FileName)))
                {
                    if(dialog.ShowDialog(this)!=DialogResult.OK) return;
                    using(var image=dialog.Result)
                    {
                        var dog=DogProfiles.Add(dialog.DogName,image,dialog.Style);
                        SetDog(dog,true);
                        RefreshMenu();
                    }
                }
            }
        });
    }
    private void EditCurrentDog()
    {
        var dog=activeDog;
        if(dog==null) return;
        RunProfileAction(()=>{
            using(var image=DogProfiles.Open(dog))
            using(var rig=new PetRigEditor(image,DogProfiles.Markers(dog)))
            {
                if(rig.ShowDialog(this)!=DialogResult.OK) return;
                var next=new AvatarMotion(image,rig.Parts,W,H,dog.Style);
                DogProfiles.SaveMarkers(dog,rig.Parts);
                avatar=next;
                animation.ResetSwab();
            }
        });
    }
    private void RemoveCurrentDog()
    {
        var dog=activeDog;
        if(dog==null || MessageBox.Show(this,"从桌宠列表移除「"+dog.Name+"」？原照片会保留。",
            "移除桌宠",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes) return;
        RunProfileAction(()=>{
            SetDog(null,true);
            DogProfiles.Remove(dog);
            RefreshMenu();
        });
    }
    private void RunProfileAction(Action action)
    {
        try {action();}
        catch(Exception error) {
            MessageBox.Show(this,"无法完成桌宠设置。\n"+error.Message,"趴趴小狗",
                MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
    }
    private void EditPort()
    {
        using (var dialog=new Form { Text="KuroCat 连接",ClientSize=new Size(330,130),
            StartPosition=FormStartPosition.CenterScreen, FormBorderStyle=FormBorderStyle.FixedDialog,
            MaximizeBox=false, MinimizeBox=false, TopMost=true, ShowInTaskbar=false })
        using (var label=new Label { Text="填入 KuroCat 设置中 OBS 浏览器源的端口。",Left=14,Top=14,Width=300 })
        using (var value=new NumericUpDown { Minimum=1024,Maximum=65535,Value=kuroPort,Left=14,Top=44,Width=112 })
        using (var ok=new Button { Text="连接", DialogResult=DialogResult.OK, Left=230, Top=90, Width=80 })
        {
            dialog.Controls.AddRange(new Control[] { label,value,ok });
            dialog.AcceptButton=ok;
            if (dialog.ShowDialog() == DialogResult.OK)
            { kuroPort=(int)value.Value; useKuro=true; SetSource(); SavePreferences(); }
        }
    }
    private void LoadPreferences()
    {
        try
        {
            var lines=File.ReadAllLines(prefs);
            int x,y,port;
            if (lines.Length<7) return;
            if (lines.Length>=8) barkSound=lines[7]!="0";
            if(int.TryParse(lines[0],out x) && int.TryParse(lines[1],out y)) Location=new Point(x,y);
            TopMost=lines[2]!="0"; keyResponse=lines[3]!="0";
            useKuro=lines[4]=="1"; keyboardVisible=lines[5]=="1";
            if(int.TryParse(lines[6],out port) && port>=1024 && port<=65535) kuroPort=port;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    private void SavePreferences()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(prefs));
            File.WriteAllLines(prefs,new [] { Left.ToString(),Top.ToString(),TopMost ? "1":"0",
                keyResponse ? "1":"0",useKuro ? "1":"0",keyboardVisible ? "1":"0",kuroPort.ToString(),barkSound ? "1":"0" });
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop(); timer.Dispose(); kuro.Dispose(); tray.Dispose(); menu.Dispose();
        StopKeyboard();
        barkAudio.Stop(); barkAudio.Dispose();
        if (canvas!=null) canvas.Dispose();
        if (previous!=IntPtr.Zero) Native.SelectObject(memoryDc,previous);
        if (dib!=IntPtr.Zero) Native.DeleteObject(dib);
        if (memoryDc!=IntPtr.Zero) Native.DeleteDC(memoryDc);
        base.OnFormClosed(e);
    }
}

internal sealed class Clock
{
    private readonly Stopwatch time=Stopwatch.StartNew();
    private readonly Random random=new Random();
    private readonly long[] paws={-10000,-10000};
    private int next;
    private int remaining;
    private long demo, patted=-10000, blink=1900;
    private long spat=-10000;
    private bool barkPending;
    private float tailPhase;
    private long lastFrame;
    internal float Breath, Blink, Tilt, Ears, Left, Right, Heart, Keyboard, SwabAge, Jaw, Tail;
    internal bool SwabOut { get { return SwabAge>=0 && SwabAge<2.86f; } }
    internal void ResetSwab() {spat=-10000;barkPending=false;SwabAge=10;Jaw=0;}
    internal void SpitSwab()
    {
        long now=time.ElapsedMilliseconds;
        if (now-spat<2860) return;
        spat=now;
        barkPending=true;
    }
    internal bool TakeBarkCue()
    {
        if (!SwabOut) barkPending=false;
        if (!barkPending || SwabAge<.24f) return false;
        barkPending=false;
        return true;
    }
    internal void Pet() { patted=time.ElapsedMilliseconds; }
    internal void Type() { paws[next]=time.ElapsedMilliseconds; next=1-next; }
    internal void Demo() { remaining=9; demo=time.ElapsedMilliseconds; }
    private static float Pulse(long age,int duration)
    { return age>=0 && age<duration ? (float)Math.Sin(age*Math.PI/duration) : 0; }
    internal void Advance()
    {
        long now=time.ElapsedMilliseconds;
        SwabAge=(now-spat)/1000f;
        float excitement=SwabOut ? 1 : 0;
        float delta=Math.Min(60, now-lastFrame)*.001f;
        lastFrame=now;
        tailPhase+=delta*(6.6f+excitement*6f);
        if (tailPhase>=Math.PI*2) tailPhase-=(float)Math.PI*2;
        Tail=.21f+(float)Math.Sin(tailPhase)*(.27f+excitement*.13f);
        Jaw=Math.Max(Pulse(now-spat-235,285),Pulse(now-spat-614,245));
        if (remaining>0 && now>=demo) { Type(); remaining--; demo=now+145; }
        if (now-blink>220) blink=now+random.Next(2400,4900);
        float pet=Pulse(now-patted,870);
        Left=Pulse(now-paws[0],260)*22;
        Right=Pulse(now-paws[1],260)*22;
        Breath=(float)Math.Sin(now*.0024)*2.1f;
        Blink=Math.Max(Pulse(now-blink,180),pet);
        Ears=pet*(float)Math.Sin((now-patted)*.038)*7;
        Tilt=pet*.14f+(Left-Right)*.003f-Jaw*.10f;
        Heart=(now-patted)/1050f;
        Keyboard=Math.Max(0,Math.Min(1,1-(now-Math.Max(paws[0],paws[1])-110)/730f));
    }
}

// KuroCat v5.1.3 OBS Browser Source protocol. Only animations and the privacy state are consumed.
internal enum KuroSignal { Connected, Disconnected, Key, Private, Public }
internal sealed class KuroSource : IDisposable
{
    private readonly object sync=new object();
    private readonly Action<int,KuroSignal> receive;
    private int generation;
    private HttpWebRequest active;
    private static readonly Regex KeyDown=new Regex("\x22kind\x22\\s*:\\s*\x22keyDown\x22",RegexOptions.Compiled);
    private static readonly Regex Repeat=new Regex("\x22repeat\x22\\s*:\\s*true",RegexOptions.Compiled);
    private static readonly Regex Privacy=new Regex("\x22privacy\x22\\s*:\\s*(true|false)",RegexOptions.Compiled);
    internal KuroSource(Action<int,KuroSignal> receive) { this.receive=receive; }
    internal bool IsCurrent(int id) { lock(sync) return id==generation; }
    internal void Reset(int port)
    {
        int id;
        lock(sync) { id=++generation; if(active!=null) active.Abort(); active=null; }
        if (port==0) return;
        new Thread(()=>Read(id,port)) { IsBackground=true }.Start();
    }
    private void Read(int id,int port)
    {
        while (IsCurrent(id))
        {
            HttpWebRequest request=null;
            bool live=false;
            try
            {
                request=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+port+"/obs/events");
                request.Proxy=null; request.AllowAutoRedirect=false;
                request.Timeout=3500; request.ReadWriteTimeout=35000;
                request.Accept="text/event-stream";
                lock(sync) { if (id!=generation) return; active=request; }
                using (var response=(HttpWebResponse)request.GetResponse())
                {
                    if (!response.ContentType.StartsWith("text/event-stream", StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Expected KuroCat event stream.");
                    using (var reader=new StreamReader(response.GetResponseStream()))
                    {
                        string line, kind="";
                        while (IsCurrent(id) && (line=reader.ReadLine())!=null)
                        {
                            if (line.StartsWith("event: ",StringComparison.Ordinal)) kind=line.Substring(7);
                            else if (line.StartsWith("data: ",StringComparison.Ordinal))
                            {
                                string value=line.Substring(6);
                                if (kind=="state")
                                {
                                    var state=Privacy.Match(value);
                                    if (!state.Success) continue;
                                    if (!live) { live=true; receive(id,KuroSignal.Connected); }
                                    receive(id,state.Groups[1].Value=="true" ? KuroSignal.Private : KuroSignal.Public);
                                }
                                else if (live && kind=="privacy")
                                    receive(id,value=="true" ? KuroSignal.Private : KuroSignal.Public);
                                else if (live && kind=="input" && KeyDown.IsMatch(value) && !Repeat.IsMatch(value))
                                    receive(id,KuroSignal.Key);
                            }
                            else if (line.Length==0) kind="";
                        }
                    }
                }
            }
            catch (WebException) { }
            catch (IOException) { }
            finally
            {
                lock(sync) { if (active==request) active=null; }
                if (live && IsCurrent(id)) receive(id,KuroSignal.Disconnected);
            }
            for (int n=0; n<15 && IsCurrent(id); n++) Thread.Sleep(200);
        }
    }
    public void Dispose() { Reset(0); }
}

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { internal int X,Y; internal Point(int x,int y){X=x;Y=y;} }
    [StructLayout(LayoutKind.Sequential,Pack=1)]
    internal struct Blend { internal byte Operation,Flags,Alpha,Format; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfo
    {
        internal int HeaderSize,Width,Height;
        internal ushort Planes,BitCount;
        internal int Compression,Size,XResolution,YResolution,Used,Important;
        internal int Color;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect { internal int Left,Top,Right,Bottom; }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] internal static extern IntPtr FindWindow(string type,string name);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    [DllImport("user32.dll",SetLastError=true)] internal static extern bool UpdateLayeredWindow(IntPtr h,IntPtr dest,ref Point p,ref Point s,IntPtr source,ref Point at,int key,ref Blend blend,int flags);
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32.dll")] internal static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapInfo info,uint colors,out IntPtr bits,IntPtr file,uint offset);
    [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc,IntPtr item);
    [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr item);
    [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
    internal delegate IntPtr KeyCallback(int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll",SetLastError=true)] private static extern IntPtr SetWindowsHookEx(int id,KeyCallback callback,IntPtr module,uint thread);
    [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] internal static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr message,IntPtr data);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
    internal static IntPtr ListenKeyboard(KeyCallback callback)
    { return SetWindowsHookEx(13,callback,GetModuleHandle(null),0); }
}