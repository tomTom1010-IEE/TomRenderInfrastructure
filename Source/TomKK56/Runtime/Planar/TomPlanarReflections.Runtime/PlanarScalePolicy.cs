using System;

namespace TomRenderInfrastructure.Planar
{
    [Serializable] public sealed class PlanarScaleStatus {
        public bool enabled,overBudget,floorOverBudget;
        public float scale;
        public double budgetMs,medianMirrorMs;
        public long switches,acceptedSamples;
        public string state;
    }
    internal sealed class PlanarScalePolicy {
        internal const double DefaultBudget=6;
        internal static readonly float[] Scales={.5f,.375f,.25f};
        readonly double[] window=new double[8],retryBelow={double.MaxValue,double.MaxValue,double.MaxValue};
        double changed,promotionMedian;
        int n,high,low,promoted=-1;
        internal int tier;
        internal double budget,median=-1;
        internal long switches,samples;
        internal string state="warming";
        internal PlanarScalePolicy(double b){budget=b;}
        internal void Fallback(string why){
            if(tier!=0)++switches;
            tier=0;n=high=low=0;median=-1;state=why;promoted=-1;
            for(int i=0;i<3;i++)retryBelow[i]=double.MaxValue;
        }
        internal bool Sample(double ms,double now){
            if(!(ms>0) || double.IsInfinity(ms))return false;
            ++samples;window[n++]=ms;if(n<window.Length)return false;
            Array.Sort(window);median=(window[3]+window[4])*.5;n=0;state="tracking";
            high=median>budget*1.1?high+1:0;low=median<budget*.75?low+1:0;
            if(now-changed<2)return false;
            int next=tier;
            if(high>=2 && tier<2){
                next++;
                // A failed promotion must see a materially cheaper workload before retrying.
                if(promoted==tier)retryBelow[next]=promotionMedian*.8;
                promoted=-1;
            }else if(low>=4 && tier>0 && median<retryBelow[tier]){
                next--;promoted=next;promotionMedian=median;retryBelow[tier]=double.MaxValue;
            }else return false;
            tier=next;changed=now;++switches;high=low=0;median=-1;state="warming";return true;
        }
    }
}
