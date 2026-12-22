using System;
using UnityEngine;

namespace WarGame
{
    /// <summary>
    /// Deterministic, thread-safe 2D gradient noise and fractal Brownian motion (fBm).
    /// Safe to sample concurrently from Parallel.For workers during map painting.
    /// </summary>
    public sealed class SeededNoise
    {
        private readonly int[] _perm;
        private readonly float[] _gx;
        private readonly float[] _gy;

        public SeededNoise(int seed)
        {
            var rng = new System.Random(seed);
            int[] p = new int[256];
            for (int i = 0; i < 256; i++) p[i] = i;
            for (int i = 255; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                int tmp = p[i];
                p[i] = p[j];
                p[j] = tmp;
            }

            _perm = new int[512];
            for (int i = 0; i < 512; i++) _perm[i] = p[i & 255];

            _gx = new float[256];
            _gy = new float[256];
            for (int i = 0; i < 256; i++)
            {
                double angle = rng.NextDouble() * Math.PI * 2.0;
                _gx[i] = (float)Math.Cos(angle);
                _gy[i] = (float)Math.Sin(angle);
            }
        }

        /// <summary>
        /// Evaluates 2D Perlin gradient noise in approximately [-1, 1].
        /// </summary>
        public float Noise(float x, float y)
        {
            int xi = FastFloor(x);
            int yi = FastFloor(y);
            float xf = x - xi;
            float yf = y - yi;

            xi &= 255;
            yi &= 255;

            float u = xf * xf * xf * (xf * (xf * 6f - 15f) + 10f);
            float v = yf * yf * yf * (yf * (yf * 6f - 15f) + 10f);

            int aa = _perm[_perm[xi] + yi];
            int ab = _perm[_perm[xi] + yi + 1];
            int ba = _perm[_perm[xi + 1] + yi];
            int bb = _perm[_perm[xi + 1] + yi + 1];

            float gaa = _gx[aa] * xf + _gy[aa] * yf;
            float gba = _gx[ba] * (xf - 1f) + _gy[ba] * yf;
            float gab = _gx[ab] * xf + _gy[ab] * (yf - 1f);
            float gbb = _gx[bb] * (xf - 1f) + _gy[bb] * (yf - 1f);

            float x1 = gaa + (gba - gaa) * u;
            float x2 = gab + (gbb - gab) * u;
            return x1 + (x2 - x1) * v;
        }

        /// <summary>
        /// Evaluates multi-octave fractal Brownian motion mapped into [0, 1].
        /// </summary>
        public float Fbm(float x, float y, int octaves = 4)
        {
            float sum = 0f;
            float amp = 1f;
            float freq = 1f;
            float norm = 0f;

            for (int i = 0; i < octaves; i++)
            {
                sum += amp * Noise(x * freq, y * freq);
                norm += amp;
                amp *= 0.5f;
                freq *= 2.03f;
            }

            float val = (sum / norm) * 0.9f + 0.5f;
            return val < 0f ? 0f : (val > 1f ? 1f : val);
        }

        private static int FastFloor(float x)
        {
            int i = (int)x;
            return x < i ? i - 1 : i;
        }
    }
}
