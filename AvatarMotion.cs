using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed class AvatarMotion
{
    private readonly int width,height;
    private readonly int[] texture;
    private readonly float[] head,pawL,pawR,eyeY,eyeWeight,tailWeight;
    private readonly Rectangle stage;
    private readonly PointF?[] world;
    private readonly PointF headCenter;
    private readonly float eyeRadius;
    private readonly float tailMoveX,tailMoveY;
    private readonly bool hasPaws;
    private readonly MotionStyle style;
    private readonly float[] swayByRow;

    internal PointF? Mouth { get {return world[7];} }
    internal PointF Heart { get {return new PointF(Math.Min(width-44,headCenter.X+stage.Width*.24f),Math.Max(38,headCenter.Y-18));} }
    internal float KeyboardX
    {
        get
        {
            if (world[3].HasValue && world[4].HasValue)
                return Math.Max(18,Math.Min(width-182,(world[3].Value.X+world[4].Value.X)/2-82));
            return (width-164)/2;
        }
    }

    internal AvatarMotion(Bitmap avatar,PointF?[] markers,int width,int height,MotionStyle style)
    {
        this.style=style; this.width=width;this.height=height;
        double scale=Math.Min((width-72)/(double)avatar.Width,(height-66)/(double)avatar.Height);
        int w=Math.Max(1,(int)(avatar.Width*scale)),h=Math.Max(1,(int)(avatar.Height*scale));
        stage=new Rectangle((width-w)/2,height-33-h,w,h);
        world=new PointF?[markers.Length];
        for (int i=0;i<markers.Length;i++) if (markers[i].HasValue)
        {
            var p=markers[i].Value;
            world[i]=new PointF(stage.Left+p.X*stage.Width,stage.Top+p.Y*stage.Height);
        }
        texture=Rasterize(avatar);
        // Weight the upper silhouette so the pivot follows an off-center subject.
        double mass=0,totalX=0,totalY=0;
        for(int y=stage.Top;y<stage.Top+h*.56f;y++)
        for(int x=stage.Left;x<stage.Right;x++)
        {
            double alpha=(uint)texture[y*width+x]>>24;
            totalX+=x*alpha; totalY+=y*alpha; mass+=alpha;
        }
        PointF center=new PointF(stage.Left+w*.5f,stage.Top+h*.33f);
        if(style!=MotionStyle.Legacy && mass>0) center=new PointF((float)(totalX/mass),(float)(totalY/mass));
        headCenter=world[0] ?? EyesCenter() ?? center;
        swayByRow=new float[height];
        for(int y=0;y<height;y++)
        {
            float reach=Math.Max(0,Math.Min(1,(stage.Bottom-y)/(float)h));
            swayByRow[y]=reach*reach*Math.Min(w*.12f,h*.08f);
        }
        hasPaws=world[3].HasValue || world[4].HasValue;
        head=new float[texture.Length]; pawL=new float[texture.Length]; pawR=new float[texture.Length];
        eyeY=new float[texture.Length]; eyeWeight=new float[texture.Length];tailWeight=new float[texture.Length];
        eyeRadius=Math.Max(4,Math.Min(10,h*.047f));
        PointF origin=world[5].GetValueOrDefault();
        PointF tip=world[6].GetValueOrDefault();
        float dx=tip.X-origin.X,dy=tip.Y-origin.Y;
        float length=(float)Math.Sqrt(dx*dx+dy*dy);
        bool hasTail=world[5].HasValue && world[6].HasValue && length>=8;
        if(hasTail)
        {
            tailMoveX=-dy*.62f;
            tailMoveY=dx*.62f;
        }

        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            int i=y*width+x;
            head[i]=Near(x,y,headCenter,Math.Max(24,w*.31f),Math.Max(23,h*.38f));
            if (world[3].HasValue) pawL[i]=Near(x,y,world[3].Value,Math.Max(18,w*.17f),Math.Max(18,h*.18f));
            if (world[4].HasValue) pawR[i]=Near(x,y,world[4].Value,Math.Max(18,w*.17f),Math.Max(18,h*.18f));
            SetEye(x,y,i,world[1]);
            SetEye(x,y,i,world[2]);
            if(!hasTail) continue;
            float along=((x-origin.X)*dx+(y-origin.Y)*dy)/(length*length);
            if(along<=0 || along>=1.5f) continue;
            float cross=Math.Abs((x-origin.X)*dy-(y-origin.Y)*dx)/length;
            float band=Math.Max(13,Math.Min(37,length*.69f));
            float feather=Math.Max(0,1-cross/band);
            float extend=Math.Max(0,1-Math.Max(0,along-1)*2);
            tailWeight[i]=Math.Min(1,along)*feather*feather*extend;
        }
    }
    private PointF? EyesCenter()
    {
        if(world[1].HasValue && world[2].HasValue)
            return new PointF((world[1].Value.X+world[2].Value.X)/2,(world[1].Value.Y+world[2].Value.Y)/2);
        return world[1] ?? world[2];
    }
    private int[] Rasterize(Bitmap avatar)
    {
        var result=new int[width*height];
        using(var img=new Bitmap(width,height,PixelFormat.Format32bppPArgb))
        {
            using(var g=Graphics.FromImage(img))
            {
                g.CompositingMode=CompositingMode.SourceCopy;
                g.InterpolationMode=InterpolationMode.HighQualityBicubic;
                g.DrawImage(avatar,stage);
            }
            BitmapData data=img.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
            try {for(int y=0;y<height;y++) Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),result,y*width,width);}
            finally {img.UnlockBits(data);}
        }
        return result;
    }
    private static float Near(float x,float y,PointF center,float rx,float ry)
    {
        float a=(x-center.X)/rx,b=(y-center.Y)/ry;
        float r=a*a+b*b;
        return r>=1 ? 0 : (1-r)*(1-r)*(1+2*r);
    }
    private void SetEye(int x,int y,int i,PointF? point)
    {
        if(!point.HasValue) return;
        float dy=y-point.Value.Y, dx=(x-point.Value.X)/(eyeRadius*1.36f);
        if(Math.Abs(dy)>eyeRadius*1.4f || Math.Abs(dx)>=1) return;
        float weight=1-dx*dx;
        if(weight<eyeWeight[i]) return;
        eyeY[i]=dy;
        eyeWeight[i]=weight;
    }
    internal void Render(int[] frame,Clock motion,bool privateMode)
    {
        float blink=Math.Max(motion.Blink,privateMode ? .95f:0);
        float tail=motion.Tail-.21f;
        float hop=hasPaws ? 0 : Math.Max(motion.Left,motion.Right)*.19f;
        float sway=0,lift=0,nod=0;
        switch(style)
        {
            case MotionStyle.Plant:
                sway=motion.Breath*.29f+motion.Tilt*2+(motion.Left-motion.Right)*.015f;
                hop=0;
                break;
            case MotionStyle.Person:
                nod=motion.Breath*.008f+motion.Tilt*.4f;
                sway=motion.Breath*.055f;
                break;
            case MotionStyle.Animal:
                lift=Math.Abs(motion.Breath)*.75f;
                nod=tail*.08f;
                break;
            case MotionStyle.Universal:
                sway=motion.Breath*.14f;
                lift=motion.Breath*.35f;
                break;
        }
        float inner=eyeRadius*.58f, outer=eyeRadius*1.4f;
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            int i=y*width+x;
            float angle=(motion.Tilt*.82f+nod)*head[i];
            float tailPhase=tailWeight[i]*tail;
            float u=x+angle*(y-headCenter.Y)+tailMoveX*tailPhase+sway*swayByRow[y];
            float v=y-angle*(x-headCenter.X)+tailMoveY*tailPhase+hop+lift
                -motion.Breath*Math.Max(0,Math.Min(1,(stage.Bottom-y)/(float)stage.Height))
                +motion.Left*pawL[i]*.69f+motion.Right*pawR[i]*.69f;
            if(blink>0 && eyeWeight[i]>0)
            {
                float h=Math.Abs(eyeY[i]);
                float closed=inner*(1-.85f*blink*eyeWeight[i]);
                float mapped=h<closed ? h*inner/closed:inner+(h-closed)*(outer-inner)/(outer-closed);
                v+=(mapped-h)*(eyeY[i]<0 ? -1:1);
            }
            int ix=(int)u,iy=(int)v;
            if(u<0||v<0||ix>=width-1||iy>=height-1){frame[i]=0;continue;}
            int j=iy*width+ix;
            frame[i]=Pet.Blend4(texture[j],texture[j+1],texture[j+width],texture[j+width+1],
                (int)((u-ix)*16),(int)((v-iy)*16));
        }
    }
}
