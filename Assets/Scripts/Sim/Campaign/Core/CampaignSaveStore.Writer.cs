using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
#if UNITY_5_3_OR_NEWER
using UnityEngine;
#endif

namespace WarGame.Campaign
{
    internal static partial class CampaignJsonCodec
    {
        // ----------------------------------------------------------------
        // Pure-C# JsonUtility-compatible Writer
        // ----------------------------------------------------------------

        private static class PureJsonWriter
        {
            public static string Write(object value, bool pretty)
            {
                var sb = new StringBuilder(4096);
                WriteValue(sb, value, pretty, 0);
                return sb.ToString();
            }

            private static void WriteIndent(StringBuilder sb, bool pretty, int depth)
            {
                if (!pretty) return;
                sb.Append('\n');
                for (int i = 0; i < depth; i++) sb.Append("  ");
            }

            private static void WriteValue(StringBuilder sb, object value, bool pretty, int depth)
            {
                if (value == null)
                {
                    sb.Append("null");
                    return;
                }

                Type t = value.GetType();

                if (t == typeof(string))
                {
                    WriteString(sb, (string)value);
                    return;
                }
                if (t == typeof(bool))
                {
                    sb.Append((bool)value ? "true" : "false");
                    return;
                }
                if (t.IsEnum)
                {
                    sb.Append(Convert.ToInt32(value, CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(int))
                {
                    sb.Append(((int)value).ToString(CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(long))
                {
                    sb.Append(((long)value).ToString(CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(float))
                {
                    float fv = (float)value;
                    if (float.IsNaN(fv) || float.IsInfinity(fv)) fv = 0f;
                    sb.Append(fv.ToString("R", CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(double))
                {
                    double dv = (double)value;
                    if (double.IsNaN(dv) || double.IsInfinity(dv)) dv = 0.0;
                    sb.Append(dv.ToString("R", CultureInfo.InvariantCulture));
                    return;
                }
                if (t == typeof(short) || t == typeof(byte) || t == typeof(sbyte) || t == typeof(ushort) || t == typeof(uint) || t == typeof(ulong))
                {
                    sb.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
                    return;
                }

                if (value is IList list)
                {
                    WriteList(sb, list, pretty, depth);
                    return;
                }

                WriteObject(sb, value, t, pretty, depth);
            }

            private static void WriteList(StringBuilder sb, IList list, bool pretty, int depth)
            {
                int count = list.Count;
                if (count == 0)
                {
                    sb.Append("[]");
                    return;
                }

                bool compactItems = count > 0 && IsPrimitiveOrString(list[0]);
                sb.Append('[');
                for (int i = 0; i < count; i++)
                {
                    if (i > 0) sb.Append(',');
                    if (!compactItems)
                        WriteIndent(sb, pretty, depth + 1);
                    else if (pretty && i > 0)
                        sb.Append(' ');
                    WriteValue(sb, list[i], pretty, depth + 1);
                }
                if (!compactItems)
                    WriteIndent(sb, pretty, depth);
                sb.Append(']');
            }

            private static bool IsPrimitiveOrString(object sample)
            {
                if (sample == null) return true;
                Type t = sample.GetType();
                return t.IsPrimitive || t.IsEnum || t == typeof(string);
            }

            private static void WriteObject(StringBuilder sb, object obj, Type type, bool pretty, int depth)
            {
                FieldInfo[] fields = GetSerializableFields(type);
                if (fields.Length == 0)
                {
                    sb.Append("{}");
                    return;
                }

                sb.Append('{');
                for (int i = 0; i < fields.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    WriteIndent(sb, pretty, depth + 1);
                    WriteString(sb, fields[i].Name);
                    sb.Append(pretty ? ": " : ":");
                    WriteValue(sb, fields[i].GetValue(obj), pretty, depth + 1);
                }
                WriteIndent(sb, pretty, depth);
                sb.Append('}');
            }

            private static void WriteString(StringBuilder sb, string s)
            {
                sb.Append('"');
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    switch (c)
                    {
                        case '"': sb.Append("\\\""); break;
                        case '\\': sb.Append("\\\\"); break;
                        case '\b': sb.Append("\\b"); break;
                        case '\f': sb.Append("\\f"); break;
                        case '\n': sb.Append("\\n"); break;
                        case '\r': sb.Append("\\r"); break;
                        case '\t': sb.Append("\\t"); break;
                        default:
                            if (c < 0x20)
                            {
                                sb.Append("\\u");
                                sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                            }
                            else
                            {
                                sb.Append(c);
                            }
                            break;
                    }
                }
                sb.Append('"');
            }
        }

    }
}
