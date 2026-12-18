using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Field)]
    public sealed class SerializeField : Attribute { }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class HeaderAttribute : Attribute
    {
        public string Header { get; }
        public HeaderAttribute(string header) { Header = header; }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class TooltipAttribute : Attribute
    {
        public string Tooltip { get; }
        public TooltipAttribute(string tooltip) { Tooltip = tooltip; }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class RangeAttribute : Attribute
    {
        public float Min { get; }
        public float Max { get; }
        public RangeAttribute(float min, float max) { Min = min; Max = max; }
    }

    [AttributeUsage(AttributeTargets.Field)]
    public sealed class HideInInspector : Attribute { }

    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public const float Deg2Rad = PI / 180f;
        public const float Rad2Deg = 180f / PI;
        public const float Epsilon = 1e-6f;

        public static float Abs(float f) => Math.Abs(f);
        public static int Abs(int v) => Math.Abs(v);
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;

        public static float Clamp(float value, float min, float max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static int Clamp(int value, int min, int max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        public static float Clamp01(float value) => Clamp(value, 0f, 1f);
        public static float Floor(float f) => (float)Math.Floor(f);
        public static int FloorToInt(float f) => (int)Math.Floor(f);
        public static float Ceil(float f) => (float)Math.Ceiling(f);
        public static int CeilToInt(float f) => (int)Math.Ceiling(f);
        public static float Round(float f) => (float)Math.Round(f);
        public static int RoundToInt(float f) => (int)Math.Round(f);
        public static float Sqrt(float f) => (float)Math.Sqrt(f);
        public static float Pow(float f, float p) => (float)Math.Pow(f, p);
        public static float Sin(float f) => (float)Math.Sin(f);
        public static float Cos(float f) => (float)Math.Cos(f);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Sign(float f) => f >= 0f ? 1f : -1f;
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        public static float InverseLerp(float a, float b, float value) => Math.Abs(b - a) > 1e-6f ? Clamp01((value - a) / (b - a)) : 0f;
        public static bool Approximately(float a, float b) => Math.Abs(b - a) < Math.Max(1e-6f * Math.Max(Math.Abs(a), Math.Abs(b)), 1e-6f);
        public static float MoveTowards(float current, float target, float maxDelta)
        {
            if (Math.Abs(target - current) <= maxDelta) return target;
            return current + Sign(target - current) * maxDelta;
        }
        public static float Repeat(float t, float length) => Clamp(t - (float)Math.Floor(t / length) * length, 0f, length);
        public static float DeltaAngle(float current, float target)
        {
            float num = Repeat(target - current, 360f);
            if (num > 180f) num -= 360f;
            return num;
        }
    }

    [Serializable]
    public struct Vector2 : IEquatable<Vector2>
    {
        public float x;
        public float y;

        public Vector2(float x, float y) { this.x = x; this.y = y; }

        public static Vector2 zero => new Vector2(0f, 0f);
        public static Vector2 one => new Vector2(1f, 1f);
        public static Vector2 up => new Vector2(0f, 1f);
        public static Vector2 right => new Vector2(1f, 0f);

        public float sqrMagnitude => x * x + y * y;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector2 normalized
        {
            get
            {
                float m = magnitude;
                return m > 1e-5f ? new Vector2(x / m, y / m) : zero;
            }
        }
        public void Normalize()
        {
            float m = magnitude;
            if (m > 1e-5f) { x /= m; y /= m; }
            else { x = 0f; y = 0f; }
        }

        public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;
        public static float Dot(Vector2 a, Vector2 b) => a.x * b.x + a.y * b.y;
        public static Vector2 Lerp(Vector2 a, Vector2 b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
        }

        public static Vector2 operator +(Vector2 a, Vector2 b) => new Vector2(a.x + b.x, a.y + b.y);
        public static Vector2 operator -(Vector2 a, Vector2 b) => new Vector2(a.x - b.x, a.y - b.y);
        public static Vector2 operator -(Vector2 a) => new Vector2(-a.x, -a.y);
        public static Vector2 operator *(Vector2 a, float d) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator *(float d, Vector2 a) => new Vector2(a.x * d, a.y * d);
        public static Vector2 operator /(Vector2 a, float d) => new Vector2(a.x / d, a.y / d);
        public static bool operator ==(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < 9.9999994E-11f;
        public static bool operator !=(Vector2 a, Vector2 b) => !(a == b);

        public bool Equals(Vector2 other) => x.Equals(other.x) && y.Equals(other.y);
        public override bool Equals(object obj) => obj is Vector2 other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(x, y);
        public override string ToString() => $"({x:F2}, {y:F2})";
    }

    [Serializable]
    public struct Vector2Int : IEquatable<Vector2Int>
    {
        public int x;
        public int y;
        public Vector2Int(int x, int y) { this.x = x; this.y = y; }
        public bool Equals(Vector2Int other) => x == other.x && y == other.y;
        public override bool Equals(object obj) => obj is Vector2Int o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(x, y);
    }

    [Serializable]
    public struct Rect
    {
        public float x;
        public float y;
        public float width;
        public float height;
        public Rect(float x, float y, float width, float height) { this.x = x; this.y = y; this.width = width; this.height = height; }
        public float xMin { get => x; set { float oldMax = xMax; x = value; width = oldMax - x; } }
        public float yMin { get => y; set { float oldMax = yMax; y = value; height = oldMax - y; } }
        public float xMax { get => x + width; set => width = value - x; }
        public float yMax { get => y + height; set => height = value - y; }
        public Vector2 center => new Vector2(x + width * 0.5f, y + height * 0.5f);
        public Vector2 min => new Vector2(xMin, yMin);
        public Vector2 max => new Vector2(xMax, yMax);
        public bool Contains(Vector2 point) => point.x >= xMin && point.x < xMax && point.y >= yMin && point.y < yMax;
        public bool Overlaps(Rect other) => other.xMax > xMin && other.xMin < xMax && other.yMax > yMin && other.yMin < yMax;
    }

    [Serializable]
    public struct Vector3 : IEquatable<Vector3>
    {
        public float x;
        public float y;
        public float z;

        public Vector3(float x, float y, float z = 0f) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero => new Vector3(0f, 0f, 0f);
        public static Vector3 one => new Vector3(1f, 1f, 1f);
        public float sqrMagnitude => x * x + y * y + z * z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;

        public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static Vector3 operator *(Vector3 a, float d) => new Vector3(a.x * d, a.y * d, a.z * d);
        public static implicit operator Vector2(Vector3 v) => new Vector2(v.x, v.y);
        public static implicit operator Vector3(Vector2 v) => new Vector3(v.x, v.y, 0f);
        public bool Equals(Vector3 other) => x.Equals(other.x) && y.Equals(other.y) && z.Equals(other.z);
        public override bool Equals(object obj) => obj is Vector3 o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(x, y, z);
    }

    [Serializable]
    public struct Color : IEquatable<Color>
    {
        public float r;
        public float g;
        public float b;
        public float a;

        public Color(float r, float g, float b, float a = 1f) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white => new Color(1f, 1f, 1f, 1f);
        public static Color black => new Color(0f, 0f, 0f, 1f);
        public static Color red => new Color(1f, 0f, 0f, 1f);
        public static Color green => new Color(0f, 1f, 0f, 1f);
        public static Color blue => new Color(0f, 0f, 1f, 1f);
        public static Color yellow => new Color(1f, 0.92156863f, 0.015686275f, 1f);
        public static Color gray => new Color(0.5f, 0.5f, 0.5f, 1f);
        public static Color clear => new Color(0f, 0f, 0f, 0f);

        public static Color Lerp(Color a, Color b, float t)
        {
            t = Mathf.Clamp01(t);
            return new Color(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);
        }

        public bool Equals(Color other) => r.Equals(other.r) && g.Equals(other.g) && b.Equals(other.b) && a.Equals(other.a);
        public override bool Equals(object obj) => obj is Color o && Equals(o);
        public override int GetHashCode() => HashCode.Combine(r, g, b, a);
    }

    [Serializable]
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static implicit operator Color(Color32 c) => new Color(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);
        public static implicit operator Color32(Color c) => new Color32(
            (byte)Mathf.RoundToInt(Mathf.Clamp01(c.r) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b) * 255f),
            (byte)Mathf.RoundToInt(Mathf.Clamp01(c.a) * 255f));
    }

    public static class ColorUtility
    {
        public static bool TryParseHtmlString(string htmlString, out Color color)
        {
            color = Color.white;
            if (string.IsNullOrWhiteSpace(htmlString)) return false;
            string s = htmlString.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length == 6 &&
                byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte r) &&
                byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte g) &&
                byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b))
            {
                color = new Color(r / 255f, g / 255f, b / 255f, 1f);
                return true;
            }
            if (s.Length == 8 &&
                byte.TryParse(s.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) &&
                byte.TryParse(s.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g) &&
                byte.TryParse(s.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b) &&
                byte.TryParse(s.Substring(6, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte a))
            {
                color = new Color(r / 255f, g / 255f, b / 255f, a / 255f);
                return true;
            }
            return false;
        }

        public static string ToHtmlStringRGB(Color color)
        {
            Color32 c = color;
            return $"{c.r:X2}{c.g:X2}{c.b:X2}";
        }
    }

    public static class Debug
    {
        public static bool SuppressLogs = false;
        public static void Log(object msg) { if (!SuppressLogs) Console.WriteLine("[UnityLog] " + msg); }
        public static void LogWarning(object msg) { if (!SuppressLogs) Console.WriteLine("[UnityWarn] " + msg); }
        public static void LogError(object msg) { Console.Error.WriteLine("[UnityErr] " + msg); }
        public static void Assert(bool cond, string msg = "") { if (!cond) throw new Exception("UnityEngine.Debug.Assert failed: " + msg); }
    }

    public static class Application
    {
        public static string persistentDataPath { get; set; } = Path.Combine(Path.GetTempPath(), "WarGameHeadlessTests");
        public static string dataPath { get; set; } = Path.Combine(Environment.CurrentDirectory, "Assets");
        public static bool isPlaying => false;
    }

    public class Object
    {
        public string name;
    }

    public class TextAsset : Object
    {
        public string text { get; }
        public byte[] bytes { get; }
        public TextAsset(string text, string name = "")
        {
            this.text = text;
            this.bytes = System.Text.Encoding.UTF8.GetBytes(text ?? "");
            this.name = name;
        }
        public TextAsset(byte[] rawBytes, string name = "")
        {
            this.bytes = rawBytes ?? Array.Empty<byte>();
            this.text = System.Text.Encoding.UTF8.GetString(this.bytes);
            this.name = name;
        }
    }

    public static class Resources
    {
        public static string ResourcesRoot = Path.Combine(Environment.CurrentDirectory, "Assets", "Resources");

        public static T Load<T>(string path) where T : Object
        {
            if (typeof(T) == typeof(TextAsset))
            {
                string norm = (path ?? "").Replace('/', Path.DirectorySeparatorChar);
                string[] candidates =
                {
                    Path.Combine(ResourcesRoot, norm),
                    Path.Combine(ResourcesRoot, norm + ".json"),
                    Path.Combine(ResourcesRoot, norm + ".txt"),
                    Path.Combine(ResourcesRoot, norm + ".bytes")
                };
                foreach (string c in candidates)
                {
                    if (File.Exists(c))
                    {
                        if (c.EndsWith(".bytes", StringComparison.OrdinalIgnoreCase))
                            return new TextAsset(File.ReadAllBytes(c), Path.GetFileNameWithoutExtension(c)) as T;
                        return new TextAsset(File.ReadAllText(c), Path.GetFileNameWithoutExtension(c)) as T;
                    }
                }
            }
            return null;
        }
    }

    public static class Random
    {
        private static System.Random _rng = new System.Random(12345);
        public static void InitState(int seed) => _rng = new System.Random(seed);
        public static float value => (float)_rng.NextDouble();
        public static float Range(float min, float max) => min + (float)_rng.NextDouble() * (max - min);
        public static int Range(int minInclusive, int maxExclusive) => _rng.Next(minInclusive, maxExclusive);
    }

    /// <summary>
    /// Field-only System.Text.Json shim emulating UnityEngine.JsonUtility semantics:
    /// - Serializes public fields only (ignores C# properties and [NonSerialized] fields)
    /// - Serializes enums as integers
    /// - Supports FromJson, ToJson, and FromJsonOverwrite
    /// </summary>
    public static class JsonUtility
    {
        private static readonly JsonSerializerOptions CompactOptions = BuildOptions(false);
        private static readonly JsonSerializerOptions PrettyOptions = BuildOptions(true);

        private static JsonSerializerOptions BuildOptions(bool pretty)
        {
            var resolver = new DefaultJsonTypeInfoResolver();
            resolver.Modifiers.Add(typeInfo =>
            {
                if (typeInfo.Kind != JsonTypeInfoKind.Object) return;
                for (int i = typeInfo.Properties.Count - 1; i >= 0; i--)
                {
                    var prop = typeInfo.Properties[i];
                    if (prop.AttributeProvider is FieldInfo fi)
                    {
                        if (Attribute.IsDefined(fi, typeof(NonSerializedAttribute)) || fi.IsStatic)
                        {
                            typeInfo.Properties.RemoveAt(i);
                        }
                    }
                    else
                    {
                        // Unity JsonUtility ignores C# properties; only fields are serialized
                        typeInfo.Properties.RemoveAt(i);
                    }
                }
            });

            return new JsonSerializerOptions
            {
                IncludeFields = true,
                WriteIndented = pretty,
                NumberHandling = JsonNumberHandling.AllowReadingFromString | JsonNumberHandling.AllowNamedFloatingPointLiterals,
                TypeInfoResolver = resolver
            };
        }

        public static string ToJson(object obj) => ToJson(obj, false);

        public static string ToJson(object obj, bool prettyPrint)
        {
            if (obj == null) return "{}";
            return JsonSerializer.Serialize(obj, obj.GetType(), prettyPrint ? PrettyOptions : CompactOptions);
        }

        public static T FromJson<T>(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return default;
            return JsonSerializer.Deserialize<T>(json, CompactOptions);
        }

        public static object FromJson(string json, Type type)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            return JsonSerializer.Deserialize(json, type, CompactOptions);
        }

        public static void FromJsonOverwrite(string json, object objectToOverwrite)
        {
            if (string.IsNullOrWhiteSpace(json) || objectToOverwrite == null) return;
            Type t = objectToOverwrite.GetType();
            object parsed = JsonSerializer.Deserialize(json, t, CompactOptions);
            if (parsed == null) return;
            foreach (FieldInfo fi in t.GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (Attribute.IsDefined(fi, typeof(NonSerializedAttribute))) continue;
                fi.SetValue(objectToOverwrite, fi.GetValue(parsed));
            }
        }
    }
}

namespace WarGame
{
    // Minimal compile-time constant stub so BattlefieldGenerator can execute headless without MonoBehaviour
    public static class BattlefieldMap
    {
        public const float MapWidth = 100f;
        public const float MapHeight = 64f;
        public const int GridW = 200;
        public const int GridH = 128;
        public const float CellSize = 0.5f;
        public static readonly UnityEngine.Rect PlayerDeployRect = new UnityEngine.Rect(4f, 8f, 22f, 48f);
        public static readonly UnityEngine.Rect EnemyDeployRect = new UnityEngine.Rect(74f, 8f, 22f, 48f);
    }
}
