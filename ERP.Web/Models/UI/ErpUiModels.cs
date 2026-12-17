namespace ERP.Web.Models.UI;

public sealed record ErpBreadcrumbItem(string Label, string? Url = null, string? Icon = null);

public sealed record ErpBadgeItem(string Text, string Variant = "neutral", string? Icon = null, bool ShowDot = false);

public sealed class ErpPageHeaderModel
{
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public string? Icon { get; set; }
    public List<ErpBadgeItem> Badges { get; set; } = new();
    public string? BackUrl { get; set; }
    public string? BackLabel { get; set; }
}

public sealed class ErpPaginationModel
{
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; } = 1;
    public int TotalCount { get; set; }
    public int PageSize { get; set; } = 15;
    public string BaseUrl { get; set; } = string.Empty;
    public Dictionary<string, string?> QueryParams { get; set; } = new();
}

public sealed class ErpStatusBadgeModel
{
    public string Text { get; set; } = string.Empty;
    public string Variant { get; set; } = "neutral"; // primary | success | warning | danger | info | neutral
    public string? Icon { get; set; }
    public bool ShowDot { get; set; } = true;
}

public sealed class ErpStateModel
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Icon { get; set; } = "fa-solid fa-inbox";
    public string? ActionText { get; set; }
    public string? ActionUrl { get; set; }
    public string? ActionOnClick { get; set; }
    public string? ErrorCode { get; set; }
}

public sealed class ErpLoadingModel
{
    public string Mode { get; set; } = "inline"; // inline | overlay | skeleton
    public string? Message { get; set; }
    public int SkeletonRows { get; set; } = 4;
}

public sealed class ErpFilterPanelModel
{
    public string Id { get; set; } = "erpFilterPanel";
    public string? Title { get; set; }
    public int ActiveFilterCount { get; set; }
    public bool ExpandedByDefault { get; set; } = true;
}

public sealed class ErpModalModel
{
    public string Id { get; set; } = "erpModal";
    public string Title { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public string Size { get; set; } = "modal-lg"; // modal-sm | "" | modal-lg | modal-xl
    public bool StaticBackdrop { get; set; } = false;
}
