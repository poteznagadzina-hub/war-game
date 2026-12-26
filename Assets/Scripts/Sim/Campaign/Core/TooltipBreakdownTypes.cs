using System;
using System.Collections.Generic;

namespace WarGame.Campaign
{
    public enum BreakdownTone
    {
        Neutral = 0,
        Positive = 1,
        Negative = 2,
        Cap = 3,
        Warning = 4,
        Muted = 5
    }

    [Serializable]
    public struct BreakdownRow
    {
        public string label;
        public string valueText;
        public float numericValue;
        public BreakdownTone tone;
        public bool includeInSum;

        public static BreakdownRow Neutral(string label, string valueText, float numericValue = 0f, bool includeInSum = false)
        {
            return new BreakdownRow
            {
                label = label,
                valueText = valueText,
                numericValue = numericValue,
                tone = BreakdownTone.Neutral,
                includeInSum = includeInSum
            };
        }

        public static BreakdownRow Delta(string label, float amount, string suffix = "", bool includeInSum = true, string format = "+0.#;-0.#;0")
        {
            BreakdownTone tone = amount > 0.0005f
                ? BreakdownTone.Positive
                : (amount < -0.0005f ? BreakdownTone.Negative : BreakdownTone.Muted);
            return new BreakdownRow
            {
                label = label,
                valueText = amount.ToString(format) + suffix,
                numericValue = amount,
                tone = tone,
                includeInSum = includeInSum
            };
        }

        public static BreakdownRow Cap(string label, string valueText, float capValue = 0f)
        {
            return new BreakdownRow
            {
                label = label,
                valueText = valueText,
                numericValue = capValue,
                tone = BreakdownTone.Cap,
                includeInSum = false
            };
        }

        public static BreakdownRow Warning(string label, string valueText)
        {
            return new BreakdownRow
            {
                label = label,
                valueText = valueText,
                numericValue = 0f,
                tone = BreakdownTone.Warning,
                includeInSum = false
            };
        }

        public static BreakdownRow Muted(string label, string valueText)
        {
            return new BreakdownRow
            {
                label = label,
                valueText = valueText,
                numericValue = 0f,
                tone = BreakdownTone.Muted,
                includeInSum = false
            };
        }
    }

    [Serializable]
    public class TooltipBreakdown
    {
        public string title = string.Empty;
        public string finalValueText = string.Empty;
        public float finalNumericValue;
        public string summary = string.Empty;
        public string hotkeyHint = string.Empty;
        public string badgeText = string.Empty;
        public BreakdownTone badgeTone = BreakdownTone.Muted;
        public bool isCapHit;
        public readonly List<BreakdownRow> rows = new List<BreakdownRow>();

        public bool HasBreakdownRows => rows.Count > 0;

        public float SumIncludedRows()
        {
            float sum = 0f;
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].includeInSum)
                    sum += rows[i].numericValue;
            }
            return sum;
        }

        public static TooltipBreakdown Simple(string title, string summary, string hotkeyHint = "")
        {
            return new TooltipBreakdown
            {
                title = title ?? string.Empty,
                summary = summary ?? string.Empty,
                hotkeyHint = hotkeyHint ?? string.Empty
            };
        }
    }

    [Serializable]
    public class MarchPreviewData
    {
        public bool isValid;
        public int targetFiefId = -1;
        public string targetFiefName = string.Empty;
        public int travelDays;
        public string arrivalDateString = string.Empty;
        public float worldDistance;
        public float dailySupplyBurn;
        public float totalSupplyBurn;
        public float currentSupplies;
        public bool runsDryMidMarch;
        public int dryOutDay;
        public string slowestTerrainLabel = "Plains";
        public float slowestSpeedMult = 1.0f;
        public bool usesSeaLane;
        public string summaryLine = string.Empty;
        public string warningLine = string.Empty;
    }

    public enum GlossaryCategory
    {
        All = 0,
        Warfare = 1,
        Economy = 2,
        Dynasty = 3,
        Intel = 4
    }

    [Serializable]
    public class GlossaryEntry
    {
        public string id;
        public string title;
        public GlossaryCategory category;
        public string body;

        public GlossaryEntry(string id, string title, GlossaryCategory category, string body)
        {
            this.id = id;
            this.title = title;
            this.category = category;
            this.body = body;
        }
    }
}
