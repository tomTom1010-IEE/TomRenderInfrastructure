namespace TomProbeRuntime
{
    // Integer grid dimensions only. The scene persists _SHGridX/Y/Z as before.
    [System.Serializable]
    public struct ProbeGrid : System.IEquatable<ProbeGrid>
    {
        public int x, y, z;
        public ProbeGrid(int x, int y, int z) { this.x = x; this.y = y; this.z = z; }
        public bool Equals(ProbeGrid other) { return x == other.x && y == other.y && z == other.z; }
    }
}
