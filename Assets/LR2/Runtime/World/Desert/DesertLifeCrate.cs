namespace LR2.World.Detail
{
    internal sealed partial class DetailCrates
    {
        /// <summary>One crate of a chosen make, for things built at run time (the desert).</summary>
        internal void DrawMake(DetailHost h, DetailSink s, int make) => Case(h, s, make);
    }
}
