namespace ClashUwpUI.Models
{
    /// <summary>Clash 的三种代理模式。仅作为 UI 选择值；不包含任何路由或内核实现。</summary>
    public enum ProxyMode
    {
        Rule = 0,
        Global = 1,
        Direct = 2
    }
}
