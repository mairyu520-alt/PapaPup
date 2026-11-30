using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Remove only background colors that can be reached from the photo border.
// A conservative confidence check keeps the original available for difficult scenes.
internal static class PhotoSubject
{
    internal static Bitmap Extract(Bitmap photo)
    {
        if (DogPhoto.HasClearEdges(photo))
            return DogPhoto.Cutout(photo,new PointF[0]);
        int w=photo.Width,h=photo.Height;
        if(w<12 || h<12) return null;
        int[] pixels=new int[w*h];
        var rect=new Rectangle(0,0,w,h);
        var data=photo.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
        try { for(int y=0;y<h;y++) Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),pixels,y*w,w); }
        finally { photo.UnlockBits(data); }

        // Cluster border samples by color and keep the dominant background tones.
        int[] samples=new int[256],votes=new int[256];
        for(int i=0;i<64;i++)
        {
            int x=i*(w-1)/63,y=i*(h-1)/63;
            samples[4*i]=pixels[x]; samples[4*i+1]=pixels[(h-1)*w+x];
            samples[4*i+2]=pixels[y*w]; samples[4*i+3]=pixels[y*w+w-1];
        }
        int[] palette=new int[3];
        bool[] covered=new bool[samples.Length];
        int tones=0,coverage=0;
        for(int k=0;k<palette.Length;k++)
        {
            int best=0;
            for(int i=0;i<samples.Length;i++)
            {
                votes[i]=0;
                for(int j=0;j<samples.Length;j++)
                    if(!covered[j] && Distance(samples[i],samples[j])<34*34) votes[i]++;
                if(votes[i]>votes[best]) best=i;
            }
            if(votes[best]<samples.Length/9) break;
            palette[tones++]=samples[best];
            for(int i=0;i<samples.Length;i++)
                if(!covered[i] && Distance(samples[i],samples[best])<34*34) {covered[i]=true;coverage++;}
        }
        if(coverage<samples.Length*.70) return ExtractByContrast(photo);
        var queue=new int[pixels.Length];
        int read=0,write=0;
        bool[] visited=new bool[pixels.Length];
        Action<int> visit=i=>{
            if(visited[i]) return;
            visited[i]=true;
            for(int t=0;t<tones;t++)
                if(Distance(pixels[i],palette[t])<42*42) {queue[write++]=i;break;}
        };
        for(int x=0;x<w;x++) {visit(x);visit((h-1)*w+x);}
        for(int y=0;y<h;y++) {visit(y*w);visit(y*w+w-1);}
        while(read<write)
        {
            int i=queue[read++],x=i%w;
            pixels[i]=0;
            if(x>0) visit(i-1);
            if(x<w-1) visit(i+1);
            if(i>=w) visit(i-w);
            if(i<pixels.Length-w) visit(i+w);
        }
        if(write<pixels.Length*.06 || write>pixels.Length*.99) return ExtractByContrast(photo);
        using(var mask=new Bitmap(w,h,PixelFormat.Format32bppPArgb))
        {
            data=mask.LockBits(rect,ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
            try {for(int y=0;y<h;y++) Marshal.Copy(pixels,y*w,IntPtr.Add(data.Scan0,y*data.Stride),w);}
            finally {mask.UnlockBits(data);}
            try {return DogPhoto.Cutout(mask,new PointF[0]);}
            catch(ArgumentException) {return null;}
        }
    }
    // On textured backgrounds, compare the cost of crossing local color edges
    // along paths to the border. Work at preview resolution.
    private static Bitmap ExtractByContrast(Bitmap photo)
    {
        int width=photo.Width,height=photo.Height;
        double scale=Math.Min(1,180.0/Math.Max(width,height));
        int w=Math.Max(1,(int)(width*scale)),h=Math.Max(1,(int)(height*scale));
        if(Math.Min(w,h)<12) return null;
        using(var small=new Bitmap(photo,w,h))
        {
            int[] colors=new int[w*h];
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++) colors[y*w+x]=small.GetPixel(x,y).ToArgb();
            float[] background=BorderCost(colors,w,h);
            int peak=0;
            float best=0;
            for(int y=1;y<h-1;y++)
            for(int x=1;x<w-1;x++)
            {
                double dx=(x+.5)/w-.5,dy=(y+.5)/h-.5;
                float score=background[y*w+x]*(float)(1-.9*(dx*dx+dy*dy));
                if(score>best){best=score;peak=y*w+x;}
            }
            if(best<36) return null;
            float threshold=Math.Max(18,best*.32f);
            // Keep the connected subject containing the strongest interior contrast.
            var part=new bool[w*h];
            int[] frontier=new int[w*h];int size=1;
            part[peak]=true;frontier[0]=peak;
            Action<int> grow=i=>{
                if(!part[i] && background[i]>=threshold) {part[i]=true;frontier[size++]=i;}
            };
            for(int n=0;n<size;n++)
            {
                int i=frontier[n],x=i%w;
                if(x>0) grow(i-1);
                if(x<w-1) grow(i+1);
                if(i>=w) grow(i-w);
                if(i+w<part.Length) grow(i+w);
            }
            if(size<part.Length*.045 || size>part.Length*.91) return null;
            using(var matte=new Bitmap(w,h,PixelFormat.Format32bppPArgb))
            {
                for(int y=0;y<h;y++)
                for(int x=0;x<w;x++) if(part[y*w+x]) matte.SetPixel(x,y,Color.White);
                using(var enlarged=new Bitmap(matte,width,height))
                using(var result=photo.Clone(new Rectangle(0,0,width,height),PixelFormat.Format32bppPArgb))
                {
                    var rect=new Rectangle(0,0,width,height);
                    var alpha=enlarged.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);
                    var data=result.LockBits(rect,ImageLockMode.ReadWrite,PixelFormat.Format32bppPArgb);
                    try
                    {
                        int[] row=new int[width],mask=new int[width];
                        for(int y=0;y<height;y++)
                        {
                            var dst=IntPtr.Add(data.Scan0,y*data.Stride);
                            Marshal.Copy(IntPtr.Add(alpha.Scan0,y*alpha.Stride),mask,0,width);
                            Marshal.Copy(dst,row,0,width);
                            for(int x=0;x<width;x++)
                            {
                                int a=(int)((uint)mask[x]>>24),c=row[x];
                                row[x]=(a<<24)|((((c>>16)&255)*a/255)<<16)|((((c>>8)&255)*a/255)<<8)|((c&255)*a/255);
                            }
                            Marshal.Copy(row,0,dst,width);
                        }
                    }
                    finally {result.UnlockBits(data);enlarged.UnlockBits(alpha);}
                    try {return DogPhoto.Cutout(result,new PointF[0]);}
                    catch(ArgumentException){return null;}
                }
            }
        }
    }
    private static float[] BorderCost(int[] colors,int w,int h)
    {
        var cost=new float[colors.Length];
        for(int y=1;y<h-1;y++)
        for(int x=1;x<w-1;x++) cost[y*w+x]=float.MaxValue;
        // Forward/backward relaxation approximates the easiest path to an edge.
        for(int pass=0;pass<6;pass++)
        {
            bool forward=pass%2==0;
            int step=forward ? 1 : -1;
            for(int y=forward ? 1 : h-2;y>=1 && y<h-1;y+=step)
            for(int x=forward ? 1 : w-2;x>=1 && x<w-1;x+=step)
            {
                int i=y*w+x,j=i-step,k=i-step*w;
                float a=cost[j]+(float)Math.Sqrt(Distance(colors[i],colors[j]));
                float b=cost[k]+(float)Math.Sqrt(Distance(colors[i],colors[k]));
                cost[i]=Math.Min(cost[i],Math.Min(a,b));
            }
        }
        return cost;
    }
    private static int Distance(int a,int b)
    {
        int r=((a>>16)&255)-((b>>16)&255),g=((a>>8)&255)-((b>>8)&255),blue=(a&255)-(b&255);
        return r*r+g*g+blue*blue;
    }
}
