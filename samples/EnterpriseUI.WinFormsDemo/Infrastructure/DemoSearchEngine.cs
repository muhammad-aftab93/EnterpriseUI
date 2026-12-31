using System;
using System.Collections.Generic;
using System.Linq;

namespace EnterpriseUI.WinFormsDemo.Infrastructure;

public static class DemoSearchEngine
{
    public static IReadOnlyList<DemoItem> Search(IEnumerable<DemoItem> source, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            return source.ToList();

        var q = query.Trim();
        return source.Where(d =>
            d.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.Description.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.TargetControlName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.Category.Title().Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.SubCategory.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.Industry.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.ApiReference.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.Documentation.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.BestPractices.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.SourceCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
            d.Features.Any(feature => feature.Contains(q, StringComparison.OrdinalIgnoreCase)) ||
            d.Tags.Any(tag => tag.Contains(q, StringComparison.OrdinalIgnoreCase))
        ).ToList();
    }
}

