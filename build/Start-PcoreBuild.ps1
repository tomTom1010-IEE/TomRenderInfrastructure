# Windows workstation build policy. Read the topology, never assume a layout by CPU number.
function Get-PcoreBuildPolicy {
    param([ValidateRange(12,16)][int]$Workers=12)
    if(-not ('TomBuildCpuSets' -as [type])){
        Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public static class TomBuildCpuSets {
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetSystemCpuSetInformation(IntPtr data,uint size,out uint needed,IntPtr process,uint flags);
    public static int[][] Read() {
        uint needed;
        GetSystemCpuSetInformation(IntPtr.Zero,0,out needed,IntPtr.Zero,0);
        if(needed==0)throw new Win32Exception(Marshal.GetLastWin32Error());
        var data=Marshal.AllocHGlobal(checked((int)needed));
        try{
            if(!GetSystemCpuSetInformation(data,needed,out needed,IntPtr.Zero,0))throw new Win32Exception(Marshal.GetLastWin32Error());
            var cpus=new List<int[]>();
            for(int off=0;off<(int)needed;){
                var p=IntPtr.Add(data,off);
                int size=Marshal.ReadInt32(p);
                if(size<8 || size>needed-off)throw new InvalidOperationException("Incomplete CPU set record");
                if(Marshal.ReadInt32(p,4)==0){
                    if(size<20 || Marshal.ReadInt16(p,12)!=0)throw new NotSupportedException("Single processor group required");
                    cpus.Add(new int[]{Marshal.ReadByte(p,14),Marshal.ReadByte(p,15),Marshal.ReadByte(p,18)});
                }
                off+=size;
            }
            return cpus.ToArray();
        }finally{Marshal.FreeHGlobal(data);}
    }
}
'@
    }
    $sets=[TomBuildCpuSets]::Read()
    $classes=@($sets|ForEach-Object {$_[2]}|Sort-Object -Unique)
    if($classes.Count -lt 2){throw 'Cannot distinguish P and E cores; do not fall back to all CPUs'}
    $allowed=[Diagnostics.Process]::GetCurrentProcess().ProcessorAffinity.ToInt64()
    $slots=@(foreach($s in $sets){if($s[2] -eq $classes[-1] -and ($allowed -band (1L -shl $s[0]))){[pscustomobject]@{Core=$s[1];LP=$s[0]}}})
    if($slots.Count -lt $Workers){throw 'Not enough eligible P-core logical processors'}
    $ranked=foreach($grp in ($slots|Group-Object Core)){
        $siblings=@($grp.Group|Sort-Object LP)
        for($i=0;$i -lt $siblings.Count;$i++){[pscustomobject]@{Rank=$i;LP=$siblings[$i].LP}}
    }
    $ids=@($ranked|Sort-Object Rank,LP|Select-Object -First $Workers -ExpandProperty LP)
    $mask=0L
    foreach($id in $ids){$mask=$mask -bor (1L -shl $id)}
    [pscustomobject]@{workers=$Workers;logicalIds=$ids;availableP=$slots.Count;mask=$mask;maskHex=('{0:X}' -f $mask)}
}

function Start-PcoreBuild {
    param([string]$Program,[string[]]$Arguments,$Policy)
    $si=[Diagnostics.ProcessStartInfo]::new($Program)
    $si.UseShellExecute=$false;$si.CreateNoWindow=$true;$si.WindowStyle='Hidden'
    foreach($arg in $Arguments){$si.ArgumentList.Add($arg)}
    $hostProcess=[Diagnostics.Process]::GetCurrentProcess()
    $original=$hostProcess.ProcessorAffinity
    try{
        $hostProcess.ProcessorAffinity=[IntPtr]$Policy.mask
        $child=[Diagnostics.Process]::Start($si)
    }finally{$hostProcess.ProcessorAffinity=$original}
    if(!$child.HasExited -and $child.ProcessorAffinity.ToInt64() -ne $Policy.mask){
        $child.Kill();$child.WaitForExit();throw 'New build child did not inherit the P-core mask'
    }
    return $child
}
