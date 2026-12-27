using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TomRenderInfrastructure
{
    public struct RenderResourceDescriptor
    {
        public int width,height,depth;
        public RenderTextureFormat format;
        public TextureDimension dimension;
        public FilterMode filter;
        public string purpose,stage;
        public bool linear;
        public bool useMipMap,depthOnly;
        public int mipCount;
        internal int Levels {
            get {
                int full=1;for(int i=Math.Max(width,height);i>1;i>>=1)++full;
                if(mipCount<0 || mipCount>(useMipMap?full:1))throw new ArgumentOutOfRangeException("mipCount");
                return mipCount!=0?mipCount:useMipMap?full:1;
            }
        }
        public long EstimatedBytes
        {
            get
            {
                int bits=format==RenderTextureFormat.ARGBFloat?128:format==RenderTextureFormat.ARGBHalf || format==RenderTextureFormat.RGFloat?64
                    :format==RenderTextureFormat.RHalf?16:32;
                if(!useMipMap && !depthOnly && (mipCount==0 || mipCount==1))
                    return checked((long)width*height*((bits+(depth>0?32:0)+7)/8)*(dimension==TextureDimension.Cube?6:1));
                if(useMipMap){
                    switch(format){
                    case RenderTextureFormat.ARGBFloat:case RenderTextureFormat.ARGBHalf:case RenderTextureFormat.RGFloat:
                    case RenderTextureFormat.RHalf:case RenderTextureFormat.ARGB32:case RenderTextureFormat.RFloat:
                    case RenderTextureFormat.RGHalf:break;
                    default:throw new NotSupportedException("Unknown mip allocation format: "+format);
                    }
                }
                if(depthOnly && (format!=RenderTextureFormat.Depth || depth<=0 || useMipMap))throw new ArgumentException("Expected depth-only surface");
                long n=0;int w=width,h=height,levels=Levels;
                checked{
                    for(int i=0;i<levels;i++){n+=(long)w*h*(depthOnly?0:bits/8);w=Math.Max(1,w>>1);h=Math.Max(1,h>>1);}
                    return (n+(depth>0?(long)width*height*4:0))*(dimension==TextureDimension.Cube?6:1);
                }
            }
        }
    }
    // Exclusive allocation leases, not a cross-purpose texture pool. A color
    // copy, depth copy and feather field never alias merely due to equal sizes.
    public sealed class RenderResourceLease : IDisposable
    {
        static readonly HashSet<RenderResourceLease> live=new HashSet<RenderResourceLease>();
        readonly object owner;
        Camera camera;
        bool cameraBound;
        public RenderTexture Texture { get; private set; }
        public RenderResourceDescriptor Descriptor { get; private set; }
        public RenderResourceDescriptor Requested { get; private set; }
        long transientReservation;
        public long Invocation { get; private set; }
        public int CameraId { get; private set; }
        public int Generation { get; private set; }
        public bool IsActive { get { return Texture && Texture.IsCreated(); } }
        public static int Count { get { return live.Count; } }
        public static long EstimatedBytes { get { long n=0;foreach(var lease in live)n+=lease.Descriptor.EstimatedBytes+lease.transientReservation;return n; } }
        static long Used(object owner){long n=0;foreach(var lease in live)if(ReferenceEquals(lease.owner,owner))n+=lease.Descriptor.EstimatedBytes+lease.transientReservation;return n;}
        public static RenderResourceLease[] CreateGroup(object owner,RenderResourceDescriptor[] descriptors,long budget,long transientBytes){
            if(descriptors==null || descriptors.Length==0 || transientBytes<0 || budget<0)throw new ArgumentException("Invalid resource group");
            long total=checked(Used(owner)+transientBytes);
            foreach(var d in descriptors)total=checked(total+d.EstimatedBytes);
            if(total>budget)throw new InvalidOperationException("Group exceeds owner budget");
            var group=new RenderResourceLease[descriptors.Length];
            try{
                for(int i=0;i<group.Length;i++)group[i]=Allocate(owner,descriptors[i],budget,true);
                if(checked(Used(owner)+transientBytes)>budget)throw new InvalidOperationException("Actual group allocation exceeds budget");
                group[0].transientReservation=transientBytes;return group;
            }catch{foreach(var lease in group)if(lease!=null)lease.Dispose();throw;}
        }
        RenderResourceLease(object owner,RenderResourceDescriptor descriptor)
        {this.owner=owner;Descriptor=descriptor;}
        public static RenderResourceLease Create(object owner,RenderResourceDescriptor descriptor,long budgetBytes=long.MaxValue)
        {return Allocate(owner,descriptor,budgetBytes,descriptor.useMipMap || descriptor.depthOnly || descriptor.mipCount!=0);}
        static RenderResourceLease Allocate(object owner,RenderResourceDescriptor descriptor,long budgetBytes,bool reportActual)
        {
            if(owner==null)throw new ArgumentNullException("owner");
            var requested=descriptor;
            if(descriptor.dimension==TextureDimension.Unknown || descriptor.dimension==TextureDimension.None)descriptor.dimension=TextureDimension.Tex2D;
            if(descriptor.dimension!=TextureDimension.Tex2D && descriptor.dimension!=TextureDimension.Cube)throw new NotSupportedException("Unsupported owned allocation dimension");
            if(descriptor.dimension==TextureDimension.Cube && descriptor.width!=descriptor.height)throw new ArgumentException("Cubemap must be square");
            if(descriptor.width<=0 || descriptor.height<=0 || descriptor.width>SystemInfo.maxTextureSize || descriptor.height>SystemInfo.maxTextureSize
                || string.IsNullOrEmpty(descriptor.purpose) || string.IsNullOrEmpty(descriptor.stage))throw new ArgumentException("Complete allocation descriptor required");
            if(!SystemInfo.SupportsRenderTextureFormat(descriptor.format))throw new NotSupportedException("Render texture format unavailable");
            long used=Used(owner);
            if(descriptor.EstimatedBytes>budgetBytes-used)throw new InvalidOperationException("Owner render-resource budget exceeded");
            var result=new RenderResourceLease(owner,descriptor){Requested=requested};
            try
            {
                result.Texture=new RenderTexture(descriptor.width,descriptor.height,descriptor.depth,descriptor.format,
                    descriptor.linear?RenderTextureReadWrite.Linear:RenderTextureReadWrite.sRGB)
                {name=descriptor.purpose,dimension=descriptor.dimension,hideFlags=HideFlags.HideAndDontSave,filterMode=descriptor.filter,wrapMode=TextureWrapMode.Clamp,antiAliasing=1,useMipMap=descriptor.useMipMap,autoGenerateMips=false};
                if (descriptor.useMipMap && descriptor.Levels != Unity56.Mips(result.Texture))
                    throw new NotSupportedException("Unity 5.6 supports only complete render mip chains");
                if(!result.Texture.Create())throw new InvalidOperationException("Render-resource allocation failed: "+descriptor.purpose);
                if(reportActual){
                    if(Unity56.Mips(result.Texture)!=descriptor.Levels || result.Texture.width!=descriptor.width || result.Texture.height!=descriptor.height)
                        throw new NotSupportedException("Requested dimensions or mip count not allocated");
                    descriptor.mipCount=Unity56.Mips(result.Texture);descriptor.depth=result.Texture.depth;descriptor.format=result.Texture.format;
                    result.Descriptor=descriptor;
                }
                result.Bind(UnityCameraHub.Coordinator.Current);live.Add(result);return result;
            }
            catch {result.Dispose();throw;}
        }
        public void Bind(RenderContext context)
        {
            Invocation=context==null?0:context.Id;CameraId=context==null?0:context.CameraId;Generation=context==null?0:context.CameraGeneration;
            camera=context==null?null:UnityCameraHub.Camera(context);cameraBound=context!=null;
        }
        internal static void CollectDeadCameras()
        {
            var expired=new List<RenderResourceLease>();foreach(var lease in live)if(lease.cameraBound && !lease.camera)expired.Add(lease);
            foreach(var lease in expired)lease.Dispose();
        }
        public void Dispose()
        {
            live.Remove(this);var texture=Texture;Texture=null;
            if(texture){texture.Release();if(Application.isPlaying)UnityEngine.Object.Destroy(texture);else UnityEngine.Object.DestroyImmediate(texture);}
        }
    }
}
