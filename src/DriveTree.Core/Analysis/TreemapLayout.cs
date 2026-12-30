namespace DriveTree.Core.Analysis;

/// <summary>A rectangle in the same coordinate space passed to <see cref="TreemapLayout.Compute"/>.</summary>
public readonly record struct TreemapRect(double X, double Y, double Width, double Height)
{
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public double Area => Math.Max(0, Width) * Math.Max(0, Height);
}

/// <summary>
/// Squarified treemap layout (Bruls, Huizing and van Wijk). Input order is preserved in the
/// returned list: a zero or negative weight receives an empty rectangle.
/// </summary>
public static class TreemapLayout
{
    public static List<TreemapRect> Compute(
        IReadOnlyList<double> weights,
        double x,
        double y,
        double width,
        double height)
    {
        ArgumentNullException.ThrowIfNull(weights);
        var result = new List<TreemapRect>(weights.Count);
        for (var i = 0; i < weights.Count; i++)
            result.Add(default);

        if (width <= 0 || height <= 0)
            return result;

        var totalWeight = 0.0;
        for (var i = 0; i < weights.Count; i++)
        {
            if (double.IsFinite(weights[i]) && weights[i] > 0)
                totalWeight += weights[i];
        }
        if (totalWeight <= 0)
            return result;

        var items = new List<(int Index, double Weight)>();
        for (var i = 0; i < weights.Count; i++)
        {
            if (double.IsFinite(weights[i]) && weights[i] > 0)
                items.Add((i, weights[i]));
        }

        // Larger tiles are placed first to keep aspect ratios close to square.
        items.Sort(static (a, b) =>
        {
            var byWeight = b.Weight.CompareTo(a.Weight);
            return byWeight != 0 ? byWeight : a.Index.CompareTo(b.Index);
        });

        var scale = width * height / totalWeight;
        var remaining = new TreemapRect(x, y, width, height);
        var row = new List<(int Index, double Area)>();
        var cursor = 0;

        while (cursor < items.Count)
        {
            var area = items[cursor].Weight * scale;
            var side = Math.Min(remaining.Width, remaining.Height);
            if (row.Count == 0 || side <= 0 || WorstAspectRatio(row, area, side) <= WorstAspectRatio(row, side))
            {
                row.Add((items[cursor].Index, area));
                cursor++;
            }
            else
            {
                remaining = LayoutRow(row, remaining, result);
                row.Clear();
            }
        }

        if (row.Count > 0)
            LayoutRow(row, remaining, result);

        return result;
    }

    private static double WorstAspectRatio(List<(int Index, double Area)> row, double side)
    {
        var sum = 0.0;
        var min = double.PositiveInfinity;
        var max = 0.0;
        foreach (var item in row)
        {
            sum += item.Area;
            if (item.Area < min)
                min = item.Area;
            if (item.Area > max)
                max = item.Area;
        }
        return WorstAspectRatio(sum, min, max, side);
    }

    private static double WorstAspectRatio(List<(int Index, double Area)> row, double extraArea, double side)
    {
        var sum = extraArea;
        var min = extraArea;
        var max = extraArea;
        foreach (var item in row)
        {
            sum += item.Area;
            if (item.Area < min)
                min = item.Area;
            if (item.Area > max)
                max = item.Area;
        }
        return WorstAspectRatio(sum, min, max, side);
    }

    private static double WorstAspectRatio(double sum, double min, double max, double side)
    {
        if (sum <= 0 || min <= 0 || side <= 0)
            return double.PositiveInfinity;
        var sideSquared = side * side;
        var sumSquared = sum * sum;
        return Math.Max(sideSquared * max / sumSquared, sumSquared / (sideSquared * min));
    }

    private static TreemapRect LayoutRow(
        List<(int Index, double Area)> row,
        TreemapRect remaining,
        List<TreemapRect> result)
    {
        var sum = 0.0;
        foreach (var item in row)
            sum += item.Area;
        if (sum <= 0)
            return remaining;

        if (remaining.Width >= remaining.Height)
        {
            // A vertical column along the left edge, items stacked top to bottom.
            var rowWidth = Math.Min(remaining.Width, sum / remaining.Height);
            var cursorY = remaining.Y;
            for (var i = 0; i < row.Count; i++)
            {
                var itemHeight = i == row.Count - 1
                    ? remaining.Y + remaining.Height - cursorY
                    : row[i].Area / rowWidth;
                itemHeight = Math.Max(0, Math.Min(itemHeight, remaining.Y + remaining.Height - cursorY));
                result[row[i].Index] = new TreemapRect(remaining.X, cursorY, rowWidth, itemHeight);
                cursorY += itemHeight;
            }
            return new TreemapRect(remaining.X + rowWidth, remaining.Y, Math.Max(0, remaining.Width - rowWidth), remaining.Height);
        }
        else
        {
            // A horizontal strip along the top edge, items placed left to right.
            var rowHeight = Math.Min(remaining.Height, sum / remaining.Width);
            var cursorX = remaining.X;
            for (var i = 0; i < row.Count; i++)
            {
                var itemWidth = i == row.Count - 1
                    ? remaining.X + remaining.Width - cursorX
                    : row[i].Area / rowHeight;
                itemWidth = Math.Max(0, Math.Min(itemWidth, remaining.X + remaining.Width - cursorX));
                result[row[i].Index] = new TreemapRect(cursorX, remaining.Y, itemWidth, rowHeight);
                cursorX += itemWidth;
            }
            return new TreemapRect(remaining.X, remaining.Y + rowHeight, remaining.Width, Math.Max(0, remaining.Height - rowHeight));
        }
    }
}
