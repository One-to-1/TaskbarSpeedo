namespace TaskbarSpeedo
{
    /// <summary>
    /// A fixed-capacity ring buffer of recent download/upload samples, feeding the speed graph.
    /// Only written while the graph is enabled, so it costs nothing when the graph is off.
    /// </summary>
    public sealed class SpeedHistory
    {
        private double[] _down;
        private double[] _up;
        private int _count;   // valid entries (<= capacity)
        private int _head;    // index of the next write

        public SpeedHistory(int capacity) { Resize(capacity); }

        public int Capacity => _down.Length;
        public int Count => _count;

        /// <summary>Re-sizes and clears the buffer (call when the window or interval changes).</summary>
        public void Resize(int capacity)
        {
            if (capacity < 2) capacity = 2;
            _down = new double[capacity];
            _up = new double[capacity];
            _count = 0;
            _head = 0;
        }

        public void Clear() { _count = 0; _head = 0; }

        public void Add(double down, double up)
        {
            _down[_head] = down;
            _up[_head] = up;
            _head = (_head + 1) % _down.Length;
            if (_count < _down.Length) _count++;
        }

        /// <summary>
        /// Copies the samples oldest-first into the caller's buffers and returns how many were
        /// written. The buffers must be at least <see cref="Capacity"/> long.
        /// </summary>
        public int Snapshot(double[] down, double[] up)
        {
            int n = _count;
            int start = (_head - n + _down.Length) % _down.Length;
            for (int i = 0; i < n; i++)
            {
                int idx = (start + i) % _down.Length;
                down[i] = _down[idx];
                up[i] = _up[idx];
            }
            return n;
        }
    }
}
