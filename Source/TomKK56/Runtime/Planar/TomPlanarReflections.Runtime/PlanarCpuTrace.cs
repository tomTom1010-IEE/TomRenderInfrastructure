using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using UnityEngine;

namespace TomRenderInfrastructure.Planar
{
    [Serializable] public sealed class FrameInterval {
        public int frame; public double engineMs,sourceIntervalMs;
    }
    [Serializable] public sealed class NestedCpu {
        public int frame;
        public double wallMs,threadRunningMs,entryToPreCullMs,preCullToPreRenderMs,preRenderToReturnMs;
    }
    internal sealed class PlanarCpuTrace : IDisposable {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool GetThreadTimes(IntPtr thread,out long creation,out long exit,out long kernel,out long user);
        readonly TomPlanarReflectionControl owner;
        readonly FrameInterval[] frames=new FrameInterval[512];
        readonly NestedCpu[] nested=new NestedCpu[512];
        long nf,nn,previous,entry,preCull,preRender,running; int frame=-1;
        Camera child;
        internal PlanarCpuTrace(TomPlanarReflectionControl owner){
            this.owner=owner;Camera.onPreCull+=Pre;Camera.onPreRender+=Render;
        }
        static long Clock(){return Stopwatch.GetTimestamp();}
        static double Ms(long a,long b){return a!=0 && b>=a?(b-a)*(1000.0/Stopwatch.Frequency):-1;}
        static long ThreadTime(){long a,b,k,u;return GetThreadTimes(GetCurrentThread(),out a,out b,out k,out u)?k+u:-1;}
        void Pre(Camera c){
            if(c==child){preCull=Clock();return;}
            if(c!=owner.source || Time.frameCount==frame || (owner.screenshot!=null && owner.screenshot(c)))return;
            long now=Clock();int current=Time.frameCount;
            if(previous!=0)frames[nf++%512]=new FrameInterval{frame=current,engineMs=Time.unscaledDeltaTime*1000.0,
                sourceIntervalMs=current==frame+1?Ms(previous,now):-1};
            previous=now;frame=current;
        }
        void Render(Camera c){if(c==child)preRender=Clock();}
        internal void Enter(Camera c){child=c;preCull=preRender=0;running=ThreadTime();entry=Clock();}
        internal void Leave(){
            long done=Clock(),end=ThreadTime();
            nested[nn++%512]=new NestedCpu{frame=Time.frameCount,wallMs=Ms(entry,done),threadRunningMs=running>=0 && end>=running?(end-running)*.0001:-1,
                entryToPreCullMs=Ms(entry,preCull),preCullToPreRenderMs=Ms(preCull,preRender),preRenderToReturnMs=Ms(preRender,done)};
            child=null;
        }
        static T[] Slice<T>(T[] src,long total){int n=(int)Math.Min(total,src.Length);var a=new T[n];
            for(int i=0;i<n;i++)a[i]=src[(total-n+i)%src.Length];return a;}
        internal FrameInterval[] Frames(){return Slice(frames,nf);}
        internal NestedCpu[] Nested(){return Slice(nested,nn);}
        public void Dispose(){Camera.onPreCull-=Pre;Camera.onPreRender-=Render;child=null;}
    }
}
