using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace MidwayOverlay.Services;

internal static class DotaTexture
{
    internal static void Convert(byte[] raw, string destination, int width, int height, bool vector)
    {
        if (raw.Length<16) throw new InvalidDataException("资源头不完整。");
        int block=checked(8+BitConverter.ToInt32(raw,8)), count=BitConverter.ToInt32(raw,12);
        if (block<0 || count is <1 or >1024 || block+(long)count*12>raw.Length)
            throw new InvalidDataException("资源块目录无效。");
        for (int i=0;i<count;i++,block+=12)
        {
            if (!raw.AsSpan(block,4).SequenceEqual("DATA"u8)) continue;
            int off=checked(block+4+BitConverter.ToInt32(raw,block+4)), len=BitConverter.ToInt32(raw,block+8);
            if (off<0 || len<0 || off+(long)len>raw.Length) throw new InvalidDataException("DATA 块被截断。");
            var data=raw.AsSpan(off,len);
            if (vector)
            {
                int start=data.IndexOf("<svg"u8);
                if (start<0) throw new InvalidDataException("矢量图内容无效。");
                // Used only as an image data URI, never as document markup or executable HTML.
                File.WriteAllText(destination,Encoding.UTF8.GetString(data[start..]).TrimEnd('\0'));
                return;
            }
            if (len<28) throw new InvalidDataException("纹理头不完整。");
            int w=BitConverter.ToUInt16(data[20..]), h=BitConverter.ToUInt16(data[22..]), fmt=data[26];
            if (w is <1 or >8192 || h is <1 or >8192) throw new InvalidDataException("纹理尺寸无效。");
            var pixels=raw.AsSpan(off+len);
            using var bitmap = pixels.StartsWith(new byte[]{137,80,78,71,13,10,26,10})
                ? SKBitmap.Decode(pixels) ?? throw new InvalidDataException("无法解码 PNG 纹理。")
                : Decode(pixels,w,h,fmt,raw.AsSpan(0,off+len).IndexOf("YCoCg"u8)>=0);
            using var scaled=bitmap.Resize(new SKImageInfo(width,height,SKColorType.Rgba8888,SKAlphaType.Premul), SKFilterQuality.High)
                ?? throw new InvalidDataException("无法缩放纹理。");
            using var img=SKImage.FromBitmap(scaled);
            using var encoded=img.Encode(SKEncodedImageFormat.Webp,82) ?? throw new IOException("无法编码本机图片。");
            using var file=File.Create(destination); encoded.SaveTo(file); return;
        }
        throw new InvalidDataException("游戏资源缺少 DATA 块。");
    }

    private static SKBitmap Decode(ReadOnlySpan<byte> payload,int w,int h,int fmt,bool ycocg)
    {
        var rgba=new byte[checked(w*h*4)];
        if (fmt is 4 or 28)
        {
            if (payload.Length<rgba.Length) throw new InvalidDataException("未压缩纹理被截断。");
            payload[^rgba.Length..].CopyTo(rgba);
            if (fmt==28) for(int i=0;i<rgba.Length;i+=4) (rgba[i],rgba[i+2])=(rgba[i+2],rgba[i]);
        }
        else if (fmt is 1 or 2)
        {
            int stride=fmt==1?8:16, needed=((w+3)/4)*((h+3)/4)*stride;
            if (payload.Length<needed) throw new InvalidDataException("块压缩纹理被截断。");
            var blocks=payload[^needed..];
            Span<byte> alpha=stackalloc byte[8], rgb=stackalloc byte[12];
            for(int y=0;y<h;y+=4) for(int x=0;x<w;x+=4)
            {
                var b=blocks[..stride]; blocks=blocks[stride..]; ulong bits=0;
                if(fmt==2)
                {
                    alpha[0]=b[0];alpha[1]=b[1];int n=b[0]>b[1]?7:5;
                    for(int k=1;k<n;k++)alpha[k+1]=(byte)(((n-k)*b[0]+k*b[1])/n);
                    if(n==5){alpha[6]=0;alpha[7]=255;}
                    for(int k=0;k<6;k++)bits|=(ulong)b[k+2]<<(8*k);
                    b=b[8..];
                }
                int c0=BitConverter.ToUInt16(b),c1=BitConverter.ToUInt16(b[2..]);
                for(int k=0;k<2;k++)
                {
                    int c=k==0?c0:c1,r=c>>11,g=(c>>5)&63,bl=c&31;
                    rgb[k*3]=(byte)((r<<3)|(r>>2));rgb[k*3+1]=(byte)((g<<2)|(g>>4));rgb[k*3+2]=(byte)((bl<<3)|(bl>>2));
                }
                bool transparent=fmt==1 && c0<=c1;
                for(int k=0;k<3;k++)
                {
                    int a=rgb[k],z=rgb[3+k];
                    rgb[6+k]=(byte)(transparent?(a+z)/2:(2*a+z)/3);
                    rgb[9+k]=(byte)(transparent?0:(a+2*z)/3);
                }
                uint idx=BitConverter.ToUInt32(b[4..]);
                for(int j=0;j<4 && y+j<h;j++) for(int i=0;i<4 && x+i<w;i++)
                {
                    int p=j*4+i, color=(int)((idx>>(p*2))&3), dst=4*((y+j)*w+x+i);
                    int r=rgb[color*3],g=rgb[color*3+1],bl=rgb[color*3+2],a=fmt==2?alpha[(int)((bits>>(p*3))&7)]:(transparent&&color==3?0:255);
                    if(ycocg && fmt==2)
                    {
                        int scale=(bl>>3)+1,co=(int)Math.Floor((r-128d)/scale),cg=(int)Math.Floor((g-128d)/scale);
                        r=Math.Clamp(a+co-cg,0,255);g=Math.Clamp(a+cg,0,255);bl=Math.Clamp(a-co-cg,0,255);a=255;
                    }
                    rgba[dst]=(byte)r;rgba[dst+1]=(byte)g;rgba[dst+2]=(byte)bl;rgba[dst+3]=(byte)a;
                }
            }
        }
        else throw new InvalidDataException($"尚不支持游戏纹理格式 {fmt}。");
        var bitmap=new SKBitmap(w,h,SKColorType.Rgba8888,SKAlphaType.Unpremul);
        Marshal.Copy(rgba,0,bitmap.GetPixels(),rgba.Length);return bitmap;
    }
}
