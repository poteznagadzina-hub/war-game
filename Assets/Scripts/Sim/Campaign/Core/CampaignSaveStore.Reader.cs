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
        // Pure-C# Recursive-Descent JSON Reader
        // ----------------------------------------------------------------

        private struct PureJsonReader
        {
            private readonly string _json;
            private int _pos;

            private PureJsonReader(string json)
            {
                _json = json;
                _pos = 0;
            }

            public static object Read(string json, Type targetType)
            {
                var reader = new PureJsonReader(json);
                reader.SkipWhitespace();
                return reader.ReadValue(targetType);
            }

            private void SkipWhitespace()
            {
                while (_pos < _json.Length)
                {
                    char c = _json[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\uFEFF')
                        _pos++;
                    else
                        break;
                }
            }

            private char Peek() => _pos < _json.Length ? _json[_pos] : '\0';

            private object ReadValue(Type targetType)
            {
                SkipWhitespace();
                char c = Peek();
                if (c == '\0') return GetDefault(targetType);

                if (c == 'n')
                {
                    ConsumeLiteral("null");
                    return GetDefault(targetType);
                }

                if (c == 't' || c == 'f')
                {
                    bool b = ReadBool();
                    if (targetType == typeof(bool)) return b;
                    if (targetType == typeof(string)) return b ? "true" : "false";
                    return b;
                }

                if (c == '"')
                {
                    string s = ReadString();
                    if (targetType == typeof(string)) return s;
                    if (targetType.IsEnum)
                    {
                        if (Enum.TryParse(targetType, s, true, out object parsed)) return parsed;
                        return GetDefault(targetType);
                    }
                    if (targetType == typeof(int) && int.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out int iv)) return iv;
                    if (targetType == typeof(float) && float.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out float fv)) return fv;
                    return s;
                }

                if (c == '{')
                {
                    return ReadObject(targetType);
                }

                if (c == '[')
                {
                    return ReadArray(targetType);
                }

                // Number
                string numStr = ReadNumberToken();
                return ConvertNumber(numStr, targetType);
            }

            private object ReadObject(Type targetType)
            {
                _pos++; // '{'
                SkipWhitespace();

                object instance = null;
                Dictionary<string, FieldInfo> fieldMap = null;
                bool isValidTarget = targetType != null && targetType != typeof(object);
                if (isValidTarget)
                {
                    instance = Activator.CreateInstance(targetType);
                    fieldMap = GetFieldMap(targetType);
                }

                if (Peek() == '}')
                {
                    _pos++;
                    return instance;
                }

                while (_pos < _json.Length)
                {
                    SkipWhitespace();
                    if (Peek() == '}')
                    {
                        _pos++;
                        break;
                    }

                    string key = ReadString();
                    SkipWhitespace();
                    if (Peek() == ':') _pos++;
                    SkipWhitespace();

                    if (fieldMap != null && fieldMap.TryGetValue(key, out FieldInfo fi))
                    {
                        object fieldVal = ReadValue(fi.FieldType);
                        if (fieldVal != null || !fi.FieldType.IsValueType)
                            fi.SetValue(instance, fieldVal);
                    }
                    else
                    {
                        SkipValue();
                    }

                    SkipWhitespace();
                    if (Peek() == ',')
                    {
                        _pos++;
                    }
                    else if (Peek() == '}')
                    {
                        _pos++;
                        break;
                    }
                    else
                    {
                        break;
                    }
                }

                return instance;
            }

            private object ReadArray(Type targetType)
            {
                _pos++; // '['
                SkipWhitespace();

                bool isArray = targetType != null && targetType.IsArray;
                bool isGenericList = targetType != null && targetType.IsGenericType &&
                                     targetType.GetGenericTypeDefinition() == typeof(List<>);
                Type elemType = isArray
                    ? targetType.GetElementType()
                    : (isGenericList ? targetType.GetGenericArguments()[0] : typeof(object));

                IList list = isGenericList
                    ? (IList)Activator.CreateInstance(targetType)
                    : new ArrayList();

                if (Peek() == ']')
                {
                    _pos++;
                    return FinalizeSequence(list, isArray, elemType);
                }

                while (_pos < _json.Length)
                {
                    SkipWhitespace();
                    if (Peek() == ']')
                    {
                        _pos++;
                        break;
                    }

                    object elem = ReadValue(elemType);
                    list.Add(elem);

                    SkipWhitespace();
                    if (Peek() == ',')
                    {
                        _pos++;
                    }
                    else if (Peek() == ']')
                    {
                        _pos++;
                        break;
                    }
                    else
                    {
                        break;
                    }
                }

                return FinalizeSequence(list, isArray, elemType);
            }

            private static object FinalizeSequence(IList list, bool isArray, Type elemType)
            {
                if (!isArray) return list;
                Array arr = Array.CreateInstance(elemType, list.Count);
                for (int i = 0; i < list.Count; i++)
                {
                    arr.SetValue(list[i], i);
                }
                return arr;
            }

            private void SkipValue()
            {
                SkipWhitespace();
                char c = Peek();
                if (c == '"') { ReadString(); return; }
                if (c == '{')
                {
                    _pos++;
                    SkipWhitespace();
                    while (_pos < _json.Length && Peek() != '}')
                    {
                        ReadString();
                        SkipWhitespace();
                        if (Peek() == ':') _pos++;
                        SkipValue();
                        SkipWhitespace();
                        if (Peek() == ',') _pos++;
                        SkipWhitespace();
                    }
                    if (Peek() == '}') _pos++;
                    return;
                }
                if (c == '[')
                {
                    _pos++;
                    SkipWhitespace();
                    while (_pos < _json.Length && Peek() != ']')
                    {
                        SkipValue();
                        SkipWhitespace();
                        if (Peek() == ',') _pos++;
                        SkipWhitespace();
                    }
                    if (Peek() == ']') _pos++;
                    return;
                }
                if (c == 't') { ConsumeLiteral("true"); return; }
                if (c == 'f') { ConsumeLiteral("false"); return; }
                if (c == 'n') { ConsumeLiteral("null"); return; }
                ReadNumberToken();
            }

            private bool ReadBool()
            {
                if (Peek() == 't')
                {
                    ConsumeLiteral("true");
                    return true;
                }
                ConsumeLiteral("false");
                return false;
            }

            private void ConsumeLiteral(string lit)
            {
                if (_pos + lit.Length <= _json.Length &&
                    string.Compare(_json, _pos, lit, 0, lit.Length, StringComparison.Ordinal) == 0)
                {
                    _pos += lit.Length;
                }
                else
                {
                    while (_pos < _json.Length && char.IsLetter(_json[_pos])) _pos++;
                }
            }

            private string ReadString()
            {
                if (Peek() != '"') return string.Empty;
                _pos++; // opening quote
                int start = _pos;
                StringBuilder sb = null;

                while (_pos < _json.Length)
                {
                    char c = _json[_pos++];
                    if (c == '"')
                    {
                        if (sb == null) return _json.Substring(start, _pos - start - 1);
                        return sb.ToString();
                    }

                    if (c == '\\')
                    {
                        if (sb == null)
                        {
                            sb = new StringBuilder(_pos - start + 16);
                            sb.Append(_json, start, _pos - start - 1);
                        }
                        if (_pos >= _json.Length) break;
                        char esc = _json[_pos++];
                        switch (esc)
                        {
                            case '"': sb.Append('"'); break;
                            case '\\': sb.Append('\\'); break;
                            case '/': sb.Append('/'); break;
                            case 'b': sb.Append('\b'); break;
                            case 'f': sb.Append('\f'); break;
                            case 'n': sb.Append('\n'); break;
                            case 'r': sb.Append('\r'); break;
                            case 't': sb.Append('\t'); break;
                            case 'u':
                                if (_pos + 4 <= _json.Length)
                                {
                                    string hex = _json.Substring(_pos, 4);
                                    if (int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                        sb.Append((char)code);
                                    _pos += 4;
                                }
                                break;
                            default:
                                sb.Append(esc);
                                break;
                        }
                    }
                    else if (sb != null)
                    {
                        sb.Append(c);
                    }
                }

                return sb != null ? sb.ToString() : _json.Substring(start);
            }

            private string ReadNumberToken()
            {
                int start = _pos;
                while (_pos < _json.Length)
                {
                    char c = _json[_pos];
                    if ((c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.' || c == 'e' || c == 'E')
                        _pos++;
                    else
                        break;
                }
                return _json.Substring(start, _pos - start);
            }

            private static object ConvertNumber(string token, Type targetType)
            {
                if (string.IsNullOrEmpty(token)) return GetDefault(targetType);

                if (targetType == typeof(int))
                {
                    if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int iv)) return iv;
                    if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv)) return (int)Math.Round(dv);
                    return 0;
                }
                if (targetType == typeof(float))
                {
                    return float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out float fv) ? fv : 0f;
                }
                if (targetType == typeof(double))
                {
                    return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv) ? dv : 0.0;
                }
                if (targetType == typeof(long))
                {
                    if (long.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lv)) return lv;
                    if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double dv)) return (long)Math.Round(dv);
                    return 0L;
                }
                if (targetType.IsEnum)
                {
                    int iv = int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;
                    return Enum.ToObject(targetType, iv);
                }
                if (targetType == typeof(bool))
                {
                    return token != "0";
                }
                if (targetType == typeof(string))
                {
                    return token;
                }
                return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double fallback) ? (object)fallback : 0;
            }

            private static object GetDefault(Type t)
            {
                if (t == null || !t.IsValueType) return null;
                return Activator.CreateInstance(t);
            }
        }
    }
}
