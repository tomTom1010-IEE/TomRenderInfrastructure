using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;
using TomRenderInfrastructure;

namespace TomRenderInfrastructure.Planar
{
    [Serializable] public sealed class PlanarGpuRow {
        public PlanarClockRow clock;
        public long ordinal;
        public bool mirror,mip;
        // Negative means not measured/not applicable, never a zero-time sample.
        public double sourceMs,opaqueMs,mirrorMs=-1,mirrorWithoutMipMs=-1,mipMs=-1;
        public double mirrorBeforeOpaqueMs=-1,mirrorOpaqueMs=-1,mirrorAfterOpaqueMs=-1,mirrorThroughOpaqueMs=-1;
    }
    [Serializable] public sealed class PlanarClockRow {
        public long start,end,mirrorStart=-1,mirrorEnd=-1,hz,epoch,invocation,cpuBeginQpc,cpuEndQpc;
        public int unityFrame,source,target,age=-1;
    }
    [Serializable] public sealed class PlanarGpuReport {
        public string state,reason;
        public long submitted,valid,disjoint,dropped,incomplete;
        public PlanarGpuRow[] rows;
        public long qpcFrequency;
        public string dxgiFrameStatistics;
    }

    // KKS ships Mono x64. Only the render-event trampoline touches the D3D11
    // immediate context. No ETW, development-player profiler, GPU flush or wait.
    internal sealed class PlanarGpuTimer : IDisposable
    {
        internal const int Start=0, MirrorIn=1,ChildOpaqueIn=2,ChildOpaqueOut=3,MipIn=4,MipOut=5,MirrorOut=6,OpaqueIn=7,OpaqueOut=8,Finish=9;
        const int Cancel=10,Close=11,Fence=12,Slots=12;
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void Event(int id);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void GetObject(IntPtr self,out IntPtr result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int CreateQuery(IntPtr self,ref Desc desc,out IntPtr q);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate void QueryOp(IntPtr self,IntPtr q);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetData(IntPtr self,IntPtr q,IntPtr data,uint bytes,uint flags);
        [StructLayout(LayoutKind.Sequential)] struct Desc {public int kind, flags;}
        static T Method<T>(IntPtr p,int slot) where T:class {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(p),slot*IntPtr.Size),typeof(T));
        }
        sealed class Slot {
            public Window window; public PlanarClockRow tag;
            public int epoch; public IntPtr dj; public readonly IntPtr[] q=new IntPtr[Finish+1];
            public readonly long[] stamp=new long[Finish+1]; public int mask; public long ordinal;
        }
        sealed class Window {
            public IntPtr query;public long id,hz;public int count;public bool closed,read,bad;
        }
        [DllImport("kernel32.dll")]static extern bool QueryPerformanceCounter(out long value);
        [DllImport("kernel32.dll")]static extern bool QueryPerformanceFrequency(out long value);
        static long Qpc(){long ticks;return QueryPerformanceCounter(out ticks)?ticks:-1;}
        long qpcHz;
        readonly bool cross;
        Window window;
        readonly Queue<PlanarClockRow> tags;
        IDisposable ageObserver;
        PlanarClockRow mainTag;
        long windowSerial;
        void CloseWindow(){
            if(window==null)return;
            end(context,window.query);window.closed=true;window=null;
        }
        static readonly object gate=new object();
        static readonly Dictionary<int,PlanarGpuTimer> live=new Dictionary<int,PlanarGpuTimer>();
        static readonly Event thunk=Dispatch;
        static readonly IntPtr ptr=Marshal.GetFunctionPointerForDelegate(thunk);
        static int serial;
        readonly int key;
        readonly Slot[] slots=new Slot[Slots];
        readonly Queue<Slot> free=new Queue<Slot>(Slots),pending=new Queue<Slot>(Slots);
        readonly PlanarGpuRow[] history=new PlanarGpuRow[512];
        IntPtr device,context,scratch;
        QueryOp begin,end; GetData data;
        Slot active; long submitted,valid,disjoint,dropped,incomplete;
        volatile string error;
        Camera camera;
        CommandBuffer first,last,finish;
        Camera child;
        CommandBuffer childIn,childOut;
        bool invert;
        IDisposable listener;
        bool closing;

        readonly bool lite;
        int renderEpoch,requestedEpoch,lastEpoch;
        long lastOrdinal;
        double lastMirror;
        internal string Error {get{return error;}}
        internal void ResetSamples(){++requestedEpoch;Mark(Fence);}
        internal bool TryMirror(ref long cursor,out double ms){
            lock(gate){
                ms=lastMirror;
                if(lastEpoch!=requestedEpoch || lastOrdinal<=cursor || error!=null)return false;
                cursor=lastOrdinal;return true;
            }
        }
        internal PlanarGpuTimer(TomPlanarReflectionControl owner,Camera cam,bool mirrorOnly=false,bool crossFrame=false) {
            lite=mirrorOnly;cross=crossFrame && !lite;if(cross)tags=new Queue<PlanarClockRow>();
            lock(gate){key=checked(++serial*16);}
            try{
                if(cross && (!QueryPerformanceFrequency(out qpcHz) || qpcHz<=0))throw new NotSupportedException("Windows QPC unavailable");
                if(!cam || IntPtr.Size!=8 || SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11)
                    throw new NotSupportedException("A registered Windows x64 D3D11 source is required");
                var resource=Texture2D.whiteTexture.GetNativeTexturePtr();
                if(resource==IntPtr.Zero)throw new NotSupportedException("No D3D11 texture resource");
                Method<GetObject>(resource,3)(resource,out device);
                Method<GetObject>(device,40)(device,out context);
                begin=Method<QueryOp>(context,27);end=Method<QueryOp>(context,28);data=Method<GetData>(context,29);
                var create=Method<CreateQuery>(device,24);scratch=Marshal.AllocHGlobal(16);
                for(int i=0;i<Slots;i++){
                    var s=slots[i]=new Slot();var d=new Desc{kind=3};
                    Marshal.ThrowExceptionForHR(create(device,ref d,out s.dj));
                    d.kind=2;
                    for(int j=0;j<s.q.Length;j++)if(!lite || j==Start || j==Finish)Marshal.ThrowExceptionForHR(create(device,ref d,out s.q[j]));
                    free.Enqueue(s);
                }
                lock(gate){live.Add(key,this);}
                if(lite)return;
                camera=cam;
                Attach(ref first,CameraEvent.BeforeForwardOpaque,OpaqueIn);
                Attach(ref last,CameraEvent.AfterForwardOpaque,OpaqueOut);
                Attach(ref finish,CameraEvent.AfterEverything,Finish);
                listener=UnityCameraHub.Register(this,"Planar measurement only",249,null,
                    c=>{if(UnityCameraHub.Camera(c)!=cam || (c.Role & CameraRole.Capture)!=0 || (owner.screenshot!=null && owner.screenshot(cam)))return;
                        if(cross && error==null){
                            mainTag=new PlanarClockRow{invocation=c.Id,unityFrame=c.Frame,source=c.CameraId,target=c.TargetId,cpuBeginQpc=Qpc()};
                            lock(gate){if(tags.Count>=512){error="Source marker backlog";return;}tags.Enqueue(mainTag);}
                        }
                        Mark(Start);},
                    (c,aborted)=>{if(UnityCameraHub.Camera(c)!=cam)return;
                        if(cross && mainTag!=null && mainTag.invocation==c.Id)mainTag.cpuEndQpc=Qpc();
                        if(aborted) Mark(Cancel);});
                if(cross)ageObserver=UnityCameraHub.Register(tags,"Planar clock metadata",251,null,
                    c=>{if(mainTag!=null && mainTag.invocation==c.Id)mainTag.age=owner.PublishedAge(c.Id);},null);
            }catch(Exception ex){error=ex.GetBaseException().Message;Detach();lock(gate){live.Remove(key);Release();}}
        }
        void Attach(ref CommandBuffer b,CameraEvent e,int op){
            b=new CommandBuffer{name="Planar diagnostic timestamp"};Record(b,op);camera.AddCommandBuffer(e,b);
        }
        internal void BindMirror(Camera c){
            bool winding=!GL.invertCulling;
            if((c==child && invert==winding) || error!=null)return;
            DetachChild();child=c;
            invert=winding;
            childIn=new CommandBuffer{name="Planar mirror opaque begin"};Record(childIn,ChildOpaqueIn);
            // The render-plugin event can invalidate the mirror's winding state on D3D11.
            // GL.invertCulling brackets the whole render on 5.6.
            childOut=new CommandBuffer{name="Planar mirror opaque end"};Record(childOut,ChildOpaqueOut);
            c.AddCommandBuffer(CameraEvent.BeforeForwardOpaque,childIn);c.AddCommandBuffer(CameraEvent.AfterForwardOpaque,childOut);
        }
        internal void DetachChild(){
            if(childIn!=null){if(child)child.RemoveCommandBuffer(CameraEvent.BeforeForwardOpaque,childIn);childIn.Release();childIn=null;}
            if(childOut!=null){if(child)child.RemoveCommandBuffer(CameraEvent.AfterForwardOpaque,childOut);childOut.Release();childOut=null;}
            child=null;
        }
        internal void Record(CommandBuffer b,int op){if(error==null)b.IssuePluginEvent(ptr,key+op);}
        internal void Mark(int op){if(error==null)GL.IssuePluginEvent(ptr,key+op);}
        static void Dispatch(int id){
            lock(gate){
                PlanarGpuTimer m;if(!live.TryGetValue(id & ~15,out m))return;
                try{m.Step(id & 15);}catch(Exception e){m.error=e.GetBaseException().Message;}
            }
        }
        void Abort(){
            if(active==null)return;
            if(cross)CloseWindow();else end(context,active.dj);active.mask=0;pending.Enqueue(active);active=null;++incomplete;
        }
        void Step(int op){
            if(op==Close){Abort();CloseWindow();Release();live.Remove(key);return;}
            if(error!=null)return;
            if(op==Fence){++renderEpoch;return;}
            if(op==Cancel){Abort();return;}
            if(op==Start){
                Abort();Poll();++submitted;
                var tag=cross?tags.Dequeue():null;
                if(submitted>128 && valid==0){
                    error="No complete, ordered, non-disjoint GPU sample in 128 source invocations";return;
                }
                if(free.Count==0){++dropped;return;}
                active=free.Dequeue();active.ordinal=submitted;active.epoch=renderEpoch;active.mask=0;active.tag=tag;
                if(cross){
                    // Five is coprime with all three optional cadences.
                    // Cache its result before recycling the first slot, whose query it borrows.
                    if(window==null){window=new Window{query=active.dj,id=((long)key<<32)|++windowSerial};begin(context,window.query);}
                    active.window=window;++window.count;
                }else begin(context,active.dj);
            }
            if(active==null)return;
            if(op==MirrorIn)active.epoch=renderEpoch;
            if((active.mask&(1<<op))!=0){Abort();return;}
            end(context,active.q[op]);active.mask|=1<<op;
            if(op==Finish){
                if(cross){if(window.count>=5 || free.Count==0)CloseWindow();}else end(context,active.dj);
                pending.Enqueue(active);active=null;}
        }
        bool Read(IntPtr q,uint size){
            int hr=data(context,q,scratch,size,1); // D3D11_ASYNC_GETDATA_DONOTFLUSH
            if(hr<0)Marshal.ThrowExceptionForHR(hr);return hr==0;
        }
        void Poll(){
            while(pending.Count>0){
                var s=pending.Peek();var w=s.window;long hz;bool bad;
                if(w!=null){
                    if(!w.closed)return;
                    if(!w.read){if(!Read(w.query,16))return;w.hz=Marshal.ReadInt64(scratch);w.bad=Marshal.ReadInt32(scratch,8)!=0 || w.hz<=0;w.read=true;}
                    hz=w.hz;bad=w.bad;
                }else{
                    if(!Read(s.dj,16))return;hz=Marshal.ReadInt64(scratch);bad=Marshal.ReadInt32(scratch,8)!=0 || hz<=0;
                }
                if(!bad && s.mask!=0){
                    long prev=-1;
                    for(int j=0;j<=Finish;j++)if((s.mask&(1<<j))!=0){
                        if(!Read(s.q[j],8))return;
                        s.stamp[j]=Marshal.ReadInt64(scratch);if(s.stamp[j]<prev)bad=true;prev=s.stamp[j];
                    }
                    bool hasMirror=(s.mask&(1<<MirrorIn))!=0,hasMip=(s.mask&(1<<MipIn))!=0;
                    int expected=(1<<Start)|(1<<OpaqueIn)|(1<<OpaqueOut)|(1<<Finish);
                    if(hasMirror)expected|=(1<<MirrorIn)|(1<<ChildOpaqueIn)|(1<<ChildOpaqueOut)|(1<<MirrorOut);
                    if(hasMip)expected|=(1<<MipIn)|(1<<MipOut);
                    if(lite)expected=(1<<Start)|(1<<Finish);
                    if(s.mask!=expected || (hasMip && !hasMirror)){++incomplete;}
                    else if(!bad){
                        double k=1000.0/hz;
                        var t=s.stamp;
                        if(lite || hasMirror){
                            lastEpoch=s.epoch;lastOrdinal=s.ordinal;
                            lastMirror=lite?(t[Finish]-t[Start])*k:(t[MirrorOut]-t[MirrorIn])*k;
                        }
                        if(lite){++valid;}
                        else{
                        var r=new PlanarGpuRow{ordinal=s.ordinal,sourceMs=(t[Finish]-t[Start])*k,
                            opaqueMs=(t[OpaqueOut]-t[OpaqueIn])*k,mirror=hasMirror,mip=hasMip};
                        if(cross){
                            var x=s.tag;x.start=t[Start];x.end=t[Finish];x.hz=hz;x.epoch=w.id;
                            if(hasMirror){x.mirrorStart=t[MirrorIn];x.mirrorEnd=t[MirrorOut];}
                            r.clock=x;
                        }
                        if(hasMip)r.mipMs=(t[MipOut]-t[MipIn])*k;
                        if(hasMirror){r.mirrorMs=(t[MirrorOut]-t[MirrorIn])*k;r.mirrorWithoutMipMs=r.mirrorMs-(hasMip?r.mipMs:0);
                            r.mirrorThroughOpaqueMs=(t[ChildOpaqueOut]-t[MirrorIn])*k;
                            r.mirrorBeforeOpaqueMs=(t[ChildOpaqueIn]-t[MirrorIn])*k;
                            r.mirrorOpaqueMs=(t[ChildOpaqueOut]-t[ChildOpaqueIn])*k;
                            r.mirrorAfterOpaqueMs=(t[MirrorOut]-t[ChildOpaqueOut])*k;}
                        history[valid++%history.Length]=r;
                        }
                    }
                }
                if(bad)++disjoint;
                pending.Dequeue();free.Enqueue(s);
            }
        }
        internal PlanarGpuReport Snapshot(){
            lock(gate){
                var r=new PlanarGpuReport{state=error!=null?"unsupported":valid==0?"pending":"ready",reason=error??"",
                    submitted=submitted,valid=valid,dropped=dropped,disjoint=disjoint,incomplete=incomplete,
                    qpcFrequency=qpcHz,
                    dxgiFrameStatistics=cross?"unsupported: Unity exposes the D3D11 device/context, not the owning player swapchain":null};
                int n=(int)Math.Min(valid,history.Length);r.rows=new PlanarGpuRow[n];
                for(int i=0;i<n;i++)r.rows[i]=history[(valid-n+i)%history.Length];return r;
            }
        }
        static void Free(ref IntPtr p){if(p!=IntPtr.Zero){Marshal.Release(p);p=IntPtr.Zero;}}
        void Release(){
            foreach(var s in slots)if(s!=null){Free(ref s.dj);for(int j=0;j<s.q.Length;j++)Free(ref s.q[j]);}
            Free(ref context);Free(ref device);if(scratch!=IntPtr.Zero){Marshal.FreeHGlobal(scratch);scratch=IntPtr.Zero;}
        }
        void Remove(ref CommandBuffer b,CameraEvent e){
            if(b==null)return;if(camera)camera.RemoveCommandBuffer(e,b);b.Release();b=null;
        }
        void Detach(){
            if(ageObserver!=null){ageObserver.Dispose();ageObserver=null;}
            DetachChild();
            if(listener!=null){listener.Dispose();listener=null;}
            Remove(ref first,CameraEvent.BeforeForwardOpaque);Remove(ref last,CameraEvent.AfterForwardOpaque);Remove(ref finish,CameraEvent.AfterEverything);
        }
        public void Dispose(){
            if(closing)return;closing=true;Detach();
            lock(gate){if(!live.ContainsKey(key))return;}
            // Ordered after queued markers. The registry roots the callback until this fence.
            GL.IssuePluginEvent(ptr,key+Close);
        }
    }
}
