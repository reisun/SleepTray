using System;
using System.Drawing;
using System.Globalization;

internal static class SleepClock
{
    internal static DateTimeOffset Next(DateTimeOffset now, int wake, TimeZoneInfo zone,
        System.Collections.Generic.Dictionary<DateTime, DateTimeOffset> dates = null)
    {
        DateTime target = TimeZoneInfo.ConvertTime(now, zone).Date.AddMinutes(wake);
        for (;; target = target.AddDays(1))
        {
            DateTimeOffset scheduled;
            if (dates != null && dates.TryGetValue(target.Date, out scheduled))
            {
                if (scheduled > now) return scheduled;
                continue;
            }
            DateTime local = target;
            while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
            if (zone.IsAmbiguousTime(local))
            {
                TimeSpan[] offsets = zone.GetAmbiguousTimeOffsets(local);
                Array.Sort(offsets);
                DateTimeOffset first = new DateTimeOffset(local, offsets[1]);
                if (first > now) return first;
            }
            DateTimeOffset next = new DateTimeOffset(local, zone.GetUtcOffset(local));
            if (next > now) return next;
        }
    }

    internal static int Minutes(DateTimeOffset now, DateTimeOffset next, int latency = 0)
    {
        return Math.Max(0, (int)Math.Ceiling((next - now).TotalMinutes) - latency);
    }

    internal static string Text(int minutes)
    {
        return string.Format("{0}時間{1:00}分", minutes / 60, minutes % 60);
    }
}

internal static class TrayImage
{
    // Five pixels per digit keeps both rows legible at 100% Windows scaling.
    static readonly int[][] Digits = {
        new[]{14,17,17,17,17,17,14}, new[]{4,12,4,4,4,4,14},
        new[]{14,17,1,2,4,8,31}, new[]{30,1,1,14,1,1,30},
        new[]{2,6,10,18,31,2,2}, new[]{31,16,16,30,1,1,30},
        new[]{14,16,16,30,17,17,14}, new[]{31,1,2,4,8,8,8},
        new[]{14,17,17,14,17,17,14}, new[]{14,17,17,15,1,1,14}
    };

    internal static Bitmap Draw(int minutes, int size)
    {
        var bitmap = new Bitmap(size, size);
        string digits = (minutes / 60).ToString("00", CultureInfo.InvariantCulture)
                      + (minutes % 60).ToString("00", CultureInfo.InvariantCulture);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int row = y * 16 / size;
            int col = x * 16 / size;
            int index = (row / 8) * 2 + col / 8;
            int u = col % 8 - (col < 8 ? 2 : 1);
            int v = row % 8 - (row < 8 ? 0 : 1);
            bool ink = u >= 0 && u < 5 && v >= 0 && v < 7 &&
                (Digits[digits[index] - '0'][v] & (16 >> u)) != 0;
            bitmap.SetPixel(x, y, !ink ? Color.FromArgb(18, 27, 48)
                : row < 8 ? Color.White : Color.FromArgb(106, 232, 224));
        }
        return bitmap;
    }
}
