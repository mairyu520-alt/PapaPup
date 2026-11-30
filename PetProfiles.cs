using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

internal enum MotionStyle { Legacy, Universal, Person, Animal, Plant }

internal sealed class DogProfile
{
    internal readonly string Id, Name;
    internal readonly MotionStyle Style;
    internal DogProfile(string id,string name,MotionStyle style) { Id=id; Name=name; Style=style; }
}

internal static class DogProfiles
{
    private static readonly string Root=Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),"PapaPup","dogs");
    private static readonly string Selected=Path.Combine(Root,"selected.txt");
    internal static readonly string[] PartNames={
        "头部中央","左侧眼睛","右侧眼睛","左边前爪","右边前爪","尾巴根部","尾巴尖","嘴角（棉签）"
    };

    internal static List<DogProfile> All()
    {
        var dogs=new List<DogProfile>();
        if (!Directory.Exists(Root)) return dogs;
        foreach(string path in Directory.GetFiles(Root,"*.name"))
        {
            string id=Path.GetFileNameWithoutExtension(path);
            Guid parsed;
            if (!Guid.TryParseExact(id,"N",out parsed) || !File.Exists(PathFor(id,".png"))) continue;
            try {
                string name=File.ReadAllText(path).Trim();
                MotionStyle style=MotionStyle.Legacy;
                string styleFile=PathFor(id,".style");
                if (File.Exists(styleFile) && !Enum.TryParse(File.ReadAllText(styleFile),out style))
                    style=MotionStyle.Universal;
                if (name.Length>0) dogs.Add(new DogProfile(id,name,style));
            } catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        dogs.Sort((a,b)=>StringComparer.CurrentCulture.Compare(a.Name,b.Name));
        return dogs;
    }
    internal static DogProfile Active()
    {
        if (!File.Exists(Selected)) return null;
        string id=File.ReadAllText(Selected).Trim();
        return All().Find(d=>d.Id==id);
    }
    internal static DogProfile Add(string name,Bitmap photo,MotionStyle style)
    {
        Directory.CreateDirectory(Root);
        string id=Guid.NewGuid().ToString("N");
        string image=PathFor(id,".png");
        try {
            photo.Save(image,ImageFormat.Png);
            WriteText(PathFor(id,".style"),style.ToString());
            WriteText(PathFor(id,".name"),name.Trim());
        } catch {
            if(File.Exists(image)) File.Delete(image);
            File.Delete(PathFor(id,".style"));
            throw;
        }
        return new DogProfile(id,name.Trim(),style);
    }
    internal static void Select(DogProfile dog)
    {
        Directory.CreateDirectory(Root);
        WriteText(Selected,dog==null ? "" : dog.Id);
    }
    internal static Bitmap Open(DogProfile dog) { return DogPhoto.Open(PathFor(dog.Id,".png")); }
    internal static PointF?[] Markers(DogProfile dog)
    {
        var parts=new PointF?[PartNames.Length];
        string path=PathFor(dog.Id,".rig");
        if (!File.Exists(path)) return parts;
        string[] lines=File.ReadAllLines(path);
        for (int n=0;n<Math.Min(lines.Length,parts.Length);n++)
        {
            string[] pair=lines[n].Split(',');
            float x,y;
            if (pair.Length==2 &&
                float.TryParse(pair[0],NumberStyles.Float,CultureInfo.InvariantCulture,out x) &&
                float.TryParse(pair[1],NumberStyles.Float,CultureInfo.InvariantCulture,out y) &&
                x>=0 && x<=1 && y>=0 && y<=1) parts[n]=new PointF(x,y);
        }
        return parts;
    }
    internal static void SaveMarkers(DogProfile dog,PointF?[] parts)
    {
        var lines=new string[parts.Length];
        for (int n=0;n<parts.Length;n++)
            lines[n]=parts[n].HasValue ? string.Format(CultureInfo.InvariantCulture,"{0:R},{1:R}",parts[n].Value.X,parts[n].Value.Y) : "";
        WriteText(PathFor(dog.Id,".rig"),string.Join("\n",lines));
    }
    internal static void Remove(DogProfile dog)
    {
        File.Delete(PathFor(dog.Id,".name"));
        File.Delete(PathFor(dog.Id,".style"));
        File.Delete(PathFor(dog.Id,".rig"));
        File.Delete(PathFor(dog.Id,".png"));
    }
    private static string PathFor(string id,string extension) { return Path.Combine(Root,id+extension); }
    private static void WriteText(string path,string text)
    {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            File.WriteAllText(temp,text,new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp,path,null);
            else File.Move(temp,path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal static class DogPhoto
{
    internal static Bitmap Open(string filename)
    {
        if (new FileInfo(filename).Length>50L*1024*1024)
            throw new ArgumentException("照片超过 50 MB。请先将照片另存为较小的 JPG 或 PNG。");
        using(var stream=File.OpenRead(filename))
        using(var image=Image.FromStream(stream,true,true))
        {
            if ((long)image.Width*image.Height>68000000)
                throw new ArgumentException("照片像素过大。请先缩小照片。");
            if (Array.IndexOf(image.PropertyIdList,274)>=0)
            {
                byte[] value=image.GetPropertyItem(274).Value;
                int orientation=value.Length>0 ? value[0] : 1;
                if (orientation>=2 && orientation<=8)
                {
                    var modes=new [] {RotateFlipType.RotateNoneFlipNone,RotateFlipType.RotateNoneFlipX,
                        RotateFlipType.Rotate180FlipNone,RotateFlipType.Rotate180FlipX,RotateFlipType.Rotate90FlipX,
                        RotateFlipType.Rotate90FlipNone,RotateFlipType.Rotate270FlipX,RotateFlipType.Rotate270FlipNone};
                    image.RotateFlip(modes[orientation-1]);
                }
            }
            double scale=Math.Min(1,1440.0/Math.Max(image.Width,image.Height));
            var copy=new Bitmap(Math.Max(1,(int)Math.Round(image.Width*scale)),
                Math.Max(1,(int)Math.Round(image.Height*scale)),PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(copy))
            {
                g.CompositingMode=CompositingMode.SourceCopy;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(image,0,0,copy.Width,copy.Height);
            }
            return copy;
        }
    }
    internal static bool HasClearEdges(Bitmap image)
    {
        for (int n=0;n<=20;n++)
        {
            int x=(image.Width-1)*n/20,y=(image.Height-1)*n/20;
            if (image.GetPixel(x,0).A<16 || image.GetPixel(x,image.Height-1).A<16
                || image.GetPixel(0,y).A<16 || image.GetPixel(image.Width-1,y).A<16) return true;
        }
        return false;
    }
    internal static Bitmap Cutout(Bitmap photo,IList<PointF> outline)
    {
        var canvas=new Rectangle(0,0,photo.Width,photo.Height);
        if (outline.Count==0) return Trim(photo);
        if (outline.Count<3) throw new ArgumentException("请沿主体边缘至少点三处。");
        var points=new PointF[outline.Count];
        for(int n=0;n<points.Length;n++)
            points[n]=new PointF(outline[n].X*photo.Width,outline[n].Y*photo.Height);
        using(var path=new GraphicsPath())
        {
            path.AddPolygon(points);
            RectangleF extent=path.GetBounds();
            var bounds=Rectangle.Intersect(canvas,Rectangle.FromLTRB((int)Math.Floor(extent.Left),
                (int)Math.Floor(extent.Top),(int)Math.Ceiling(extent.Right),(int)Math.Ceiling(extent.Bottom)));
            if (bounds.Width<12 || bounds.Height<12) throw new ArgumentException("圈选范围太小，请重新圈选。");
            using(var cut=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppPArgb))
            using(var texture=new TextureBrush(photo,WrapMode.Clamp))
            {
                using(var g=Graphics.FromImage(cut))
                {
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    g.TranslateTransform(-bounds.X,-bounds.Y);
                    g.FillPath(texture,path);
                }
                return Trim(cut);
            }
        }
    }
    private static Bitmap Trim(Bitmap source)
    {
        int left=source.Width, top=source.Height, right=-1, bottom=-1;
        var pixels=source.LockBits(new Rectangle(0,0,source.Width,source.Height),
            ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try {
            var row=new int[source.Width];
            for(int y=0;y<source.Height;y++)
            {
                Marshal.Copy(IntPtr.Add(pixels.Scan0,pixels.Stride*y),row,0,source.Width);
                for(int x=0;x<row.Length;x++)
                {
                    if ((uint)row[x]>>24<20) continue;
                    left=Math.Min(left,x); right=Math.Max(right,x);
                    top=Math.Min(top,y); bottom=y;
                }
            }
        } finally { source.UnlockBits(pixels); }
        if (right<left || bottom<top || right-left<7 || bottom-top<7)
            throw new ArgumentException("没有足够大的可见区域，请调整轮廓或另选一张照片。");
        return source.Clone(Rectangle.FromLTRB(left,top,right+1,bottom+1),PixelFormat.Format32bppPArgb);
    }
}

internal sealed class PetPhotoCanvas : Control
{
    internal Bitmap Picture;
    internal readonly List<PointF> Outline=new List<PointF>();
    internal PointF?[] Markers;
    internal int ActivePart;
    internal bool ShowOutline=true;
    internal event Action<PointF> PointPicked;
    internal event Action Undo;
    private PointF? hover;

    internal PetPhotoCanvas(Bitmap photo)
    {
        Picture=photo;
        DoubleBuffered=true;
        ResizeRedraw=true;
        Dock=DockStyle.Fill;
        Margin=new Padding(0);
        Cursor=Cursors.Cross;
        BackColor=Color.FromArgb(239,237,233);
    }
    private Rectangle View()
    {
        double scale=Math.Min((ClientSize.Width-22)/(double)Picture.Width,(ClientSize.Height-22)/(double)Picture.Height);
        int w=Math.Max(1,(int)(Picture.Width*scale)),h=Math.Max(1,(int)(Picture.Height*scale));
        return new Rectangle((ClientSize.Width-w)/2,(ClientSize.Height-h)/2,w,h);
    }
    private PointF? ToImage(Point point)
    {
        var view=View();
        if (!view.Contains(point)) return null;
        return new PointF((point.X-view.X)/(float)view.Width,(point.Y-view.Y)/(float)view.Height);
    }
    private static PointF OnScreen(Rectangle view,PointF p)
    { return new PointF(view.Left+p.X*view.Width,view.Top+p.Y*view.Height); }
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g=e.Graphics;
        var view=View();
        using(var light=new SolidBrush(Color.White))
        using(var dark=new SolidBrush(Color.FromArgb(223,222,220)))
        {
            g.FillRectangle(light,view);
            for(int y=0;y<view.Height;y+=14)
            for(int x=0;x<view.Width;x+=14)
                if (((x+y)/14)%2!=0) g.FillRectangle(dark,view.X+x,view.Y+y,Math.Min(14,view.Width-x),Math.Min(14,view.Height-y));
        }
        g.InterpolationMode=InterpolationMode.HighQualityBicubic;
        g.DrawImage(Picture,view);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        using(var pin=new SolidBrush(Color.FromArgb(240,240,161,81)))
        using(var border=new Pen(Color.FromArgb(241,153,65),2))
        using(var guide=new Pen(Color.White,1.4f) { DashStyle=DashStyle.Dash })
        {
            if (ShowOutline && Outline.Count>0)
            {
                var list=Outline.ConvertAll(p=>OnScreen(view,p));
                if (list.Count>=3)
                {
                    using(var outside=new Region(view))
                    using(var path=new GraphicsPath())
                    using(var shade=new SolidBrush(Color.FromArgb(70,28,22,20)))
                    { path.AddPolygon(list.ToArray()); outside.Exclude(path); g.FillRegion(shade,outside); }
                    g.DrawLine(guide,list[list.Count-1],list[0]);
                }
                if (list.Count>=2) g.DrawLines(border,list.ToArray());
                if (hover.HasValue) g.DrawLine(guide,list[list.Count-1],OnScreen(view,hover.Value));
                foreach(var p in list) g.FillEllipse(pin,p.X-3,p.Y-3,6,6);
            }
            if (Markers==null) return;
            for (int n=0;n<Markers.Length;n++)
            {
                if (!Markers[n].HasValue) continue;
                var p=OnScreen(view,Markers[n].Value);
                using(var bubble=new SolidBrush(n==ActivePart ? Color.FromArgb(232,123,54) : Color.FromArgb(72,62,53)))
                {
                    g.FillEllipse(bubble,p.X-8,p.Y-8,16,16);
                    TextRenderer.DrawText(g,(n+1).ToString(),Font,new Rectangle((int)p.X-8,(int)p.Y-9,16,17),
                        Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPadding);
                }
            }
        }
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        hover=ToImage(e.Location);
        if (Outline.Count>0) Invalidate();
        base.OnMouseMove(e);
    }
    protected override void OnMouseLeave(EventArgs e) { hover=null; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button==MouseButtons.Right && Undo!=null){ Undo(); return; }
        var marker=ToImage(e.Location);
        if (e.Button==MouseButtons.Left && marker.HasValue && PointPicked!=null) PointPicked(marker.Value);
    }
}

internal sealed class PetImport : Form
{
    private readonly PetPhotoCanvas photo;
    private readonly TextBox name;
    private readonly Label hint;
    private readonly ComboBox cutMode,style;
    private readonly Bitmap original,automatic;
    internal MotionStyle Style { get { return (MotionStyle)(style.SelectedIndex+1); } }
    protected override void Dispose(bool disposing)
    {
        if(disposing && automatic!=null) automatic.Dispose();
        base.Dispose(disposing);
    }
    private readonly Button undo,clear;
    internal Bitmap Result;
    internal string DogName;

    internal PetImport(Bitmap image,string suggested)
    {
        Text="从照片制作桌宠";
        original=image;
        automatic=PhotoSubject.Extract(image);
        StartPosition=FormStartPosition.CenterScreen;
        Size=new Size(850,610);
        MinimumSize=new Size(650,485);
        var grid=new TableLayoutPanel { Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=4 };
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,37));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
        var top=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};
        top.Controls.Add(new Label {Text="桌宠名字",AutoSize=true,Margin=new Padding(0,8,8,0)});
        name=new TextBox {Width=190,MaxLength=40,Text=suggested.Length>40 ? suggested.Substring(0,40) : suggested};
        top.Controls.Add(name);
        top.Controls.Add(new Label {Text="动作风格",AutoSize=true,Margin=new Padding(12,8,5,0)});
        style=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=110};
        style.Items.AddRange(new object[]{"通用律动","人物","动物","植物"});
        style.SelectedIndex=0;
        top.Controls.Add(style);
        hint=new Label {Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft};
        photo=new PetPhotoCanvas(image);
        photo.PointPicked += p=>{ if(cutMode.SelectedIndex==2){photo.Outline.Add(p);RefreshHint();} };
        photo.Undo += UndoPoint;
        var bottom=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true};
        cutMode=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=135};
        cutMode.Items.AddRange(new object[]{"自动提取主体","保留整张照片","手动圈选主体"});
        cutMode.SelectedIndex=0;
        cutMode.SelectedIndexChanged += (s,e)=>RefreshHint();
        bottom.Controls.Add(cutMode);
        undo=AddButton(bottom,"撤销一点",UndoPoint);
        clear=AddButton(bottom,"重新圈选",()=>{photo.Outline.Clear();RefreshHint();});
        var save=AddButton(bottom,"生成并使用",SavePhoto);
        var cancel=AddButton(bottom,"取消",()=>{DialogResult=DialogResult.Cancel;Close();});
        grid.Controls.Add(top,0,0);grid.Controls.Add(hint,0,1);grid.Controls.Add(photo,0,2);grid.Controls.Add(bottom,0,3);
        Controls.Add(grid);
        AcceptButton=save; CancelButton=cancel;
        RefreshHint();
    }
    internal static Button AddButton(Control owner,string text,Action action)
    {
        var button=new Button {AutoSize=true,MinimumSize=new Size(75,30),Text=text,Margin=new Padding(3,5,4,0)};
        button.Click += (s,e)=>action();
        owner.Controls.Add(button);
        return button;
    }
    private void RefreshHint()
    {
        bool manual=cutMode.SelectedIndex==2;
        photo.Picture=cutMode.SelectedIndex==0 && automatic!=null ? automatic : original;
        hint.Text=manual ? "沿主体依次点击，右键撤销。"
            : cutMode.SelectedIndex==1 ? "整张照片将随动作一起移动。"
            : automatic==null ? "背景较复杂，当前使用整张照片。可改用手动圈选。"
            : "这是提取后的主体。如需修正，可切换到手动圈选。";
        photo.Cursor=manual ? Cursors.Cross : Cursors.Default;
        photo.ShowOutline=manual;
        undo.Enabled=clear.Enabled=manual && photo.Outline.Count>0;
        photo.Invalidate();
    }
    private void UndoPoint()
    {
        if (cutMode.SelectedIndex!=2 || photo.Outline.Count==0) return;
        photo.Outline.RemoveAt(photo.Outline.Count-1);
        RefreshHint();
    }
    private void SavePhoto()
    {
        DogName=name.Text.Trim();
        if (DogName.Length==0) {name.Focus(); return;}
        try {
            if (cutMode.SelectedIndex==2 && photo.Outline.Count<3)
                throw new ArgumentException("请至少点三处圈出主体，或选择保留整张照片。");
            Result=DogPhoto.Cutout(photo.Picture,cutMode.SelectedIndex!=2 ? new PointF[0] : (IList<PointF>)photo.Outline);
            DialogResult=DialogResult.OK;
            Close();
        } catch (ArgumentException error) {
            MessageBox.Show(this,error.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Information);
        }
    }
}

internal sealed class PetRigEditor : Form
{
    internal readonly PointF?[] Parts;
    internal PetRigEditor(Bitmap dog,PointF?[] initial)
    {
        Parts=(PointF?[])initial.Clone();
        Text="让小狗动起来";
        StartPosition=FormStartPosition.CenterScreen;
        Size=new Size(850,610);
        MinimumSize=new Size(650,485);
        var grid=new TableLayoutPanel {Dock=DockStyle.Fill,Padding=new Padding(14),ColumnCount=1,RowCount=4};
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,34));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,43));
        var hint=new Label {Dock=DockStyle.Fill,Text="选择要标记的部位，再点照片上的对应位置。左右按你看到的画面为准。看不见的可以跳过。"};
        var combo=new ComboBox {DropDownStyle=ComboBoxStyle.DropDownList,Width=250};
        foreach(string part in DogProfiles.PartNames) combo.Items.Add(part);
        combo.SelectedIndex=0;
        var top=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false};
        top.Controls.Add(combo);
        var count=new Label {AutoSize=true,Margin=new Padding(12,5,0,0)};
        top.Controls.Add(count);
        var view=new PetPhotoCanvas(dog) {Markers=Parts};
        var bottom=new FlowLayoutPanel {Dock=DockStyle.Fill,WrapContents=false,AutoScroll=true};
        var clear=PetImport.AddButton(bottom,"清除这个标记",()=>{Parts[combo.SelectedIndex]=null;});
        PetImport.AddButton(bottom,"下一个部位",()=>{if(combo.SelectedIndex<Parts.Length-1)combo.SelectedIndex++;});
        var save=PetImport.AddButton(bottom,"保存并使用",()=>{DialogResult=DialogResult.OK;Close();});
        var cancel=PetImport.AddButton(bottom,"取消",()=>{DialogResult=DialogResult.Cancel;Close();});
        Action sync=()=>{
            view.ActivePart=combo.SelectedIndex;
            clear.Enabled=Parts[combo.SelectedIndex].HasValue;
            count.Text=Parts[combo.SelectedIndex].HasValue ? "已标记，重新点击可调整" : "请在图片中点击对应位置";
            view.Invalidate();
        };
        combo.SelectedIndexChanged += (s,e)=>sync();
        view.PointPicked += p=>{
            Parts[combo.SelectedIndex]=p;
            if(combo.SelectedIndex<Parts.Length-1 && !Parts[combo.SelectedIndex+1].HasValue) combo.SelectedIndex++;
            sync();
        };
        view.Undo += ()=>{Parts[combo.SelectedIndex]=null;sync();};
        clear.Click += (s,e)=>sync();
        grid.Controls.Add(hint,0,0);grid.Controls.Add(top,0,1);grid.Controls.Add(view,0,2);grid.Controls.Add(bottom,0,3);
        Controls.Add(grid);
        AcceptButton=save;CancelButton=cancel;
        sync();
    }
}
