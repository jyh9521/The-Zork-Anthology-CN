using System.Collections.Generic;

namespace ZorkCN
{
    /// <summary>第 6 版特有的指令。</summary>
    public sealed partial class ZMachine
    {
        void InitHeader6() { }
        int PopUser(int stackTable) { return 0; }
        void GetCursor(int table) { SetW(table, 1); SetW(table + 2, 1); }
        void Ext6(int op) { throw Bad(); }
    }
}
