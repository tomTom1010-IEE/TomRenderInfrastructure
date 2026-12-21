using System;
using System.Collections.Generic;

namespace TomRenderInfrastructure
{
    // Capture lifetime spans faces and frames, unlike a camera invocation.
    // Existing modules keep selection, budgets, timeout and publish algorithms.
    public static class CaptureJobs
    {
        public sealed class Lease : IDisposable
        {
            public string Lane { get; internal set; }
            public long Id { get; internal set; }
            public double StartedAt { get; internal set; }
            public int SampleBudget { get; internal set; }
            public int Steps { get; private set; }
            public bool IsActive { get; private set; }
            internal Lease() { IsActive=true; }
            public void Step() { if(IsActive)++Steps; }
            public void Dispose() { if(!IsActive)return;IsActive=false;lanes.Remove(Lane); }
        }
        static readonly Dictionary<string,Lease> lanes=new Dictionary<string,Lease>(StringComparer.Ordinal);
        static long sequence;
        public static int Count { get { return lanes.Count; } }
        // Main-thread ownership only. Once submitted, the original writer must
        // finish its own coroutine (including readback/encoding) before release.
        public sealed class Ticket {
            readonly Lease lease;
            public string State { get; private set; }
            public bool CancelRequested { get; private set; }
            internal Ticket(Lease l){lease=l;State="pending";}
            public bool Submit(){if(State!="pending")return false;State="submitted";lease.Step();return true;}
            public void Cancel(){
                if(!lease.IsActive)return;
                CancelRequested=true;
                if(State=="pending"){State="cancelled-before-submit";lease.Dispose();}else State="draining";
            }
            public void Complete(bool writerFinishedSuccessfully){
                if(!lease.IsActive)return;
                State=writerFinishedSuccessfully?(CancelRequested?"cancelled-after-drain":"complete"):"error";
                lease.Dispose();
            }
            public IDisposable NativeStep(object camera){return new StepScope(this,camera);}
        }
        sealed class StepScope:IDisposable {
            internal readonly Ticket ticket;internal readonly object camera;readonly StepScope parent;
            internal StepScope(Ticket t,object c){ticket=t;camera=c;parent=current;current=this;}
            public void Dispose(){if(current!=this)throw new InvalidOperationException("Unbalanced capture step");current=parent;}
        }
        static StepScope current;
        public static bool RejectOwnedPublication(object camera){
            return current!=null && ReferenceEquals(current.camera,camera) && current.ticket.CancelRequested;
        }
        public static Ticket OpenOwned(string lane,double now){return new Ticket(Begin(lane,now,1));}
        public static Lease Begin(string lane,double now,int sampleBudget)
        {
            if(string.IsNullOrEmpty(lane))throw new ArgumentException("Capture lane required");
            if(lanes.ContainsKey(lane))throw new InvalidOperationException("Capture lane already owned: "+lane);
            var lease=new Lease{Lane=lane,Id=++sequence,StartedAt=now,SampleBudget=sampleBudget};lanes.Add(lane,lease);return lease;
        }
    }
}
