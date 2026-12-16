namespace Pros.Server.Simulation;

public readonly record struct Vec2(float X, float Y)
{
    public static readonly Vec2 Zero = new(0f, 0f);
    public static readonly Vec2 Up = new(0f, 1f);
    public static readonly Vec2 Down = new(0f, -1f);
    public static readonly Vec2 Left = new(-1f, 0f);
    public static readonly Vec2 Right = new(1f, 0f);

    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator -(Vec2 a) => new(-a.X, -a.Y);
    public static Vec2 operator *(Vec2 a, float s) => new(a.X * s, a.Y * s);
    public static Vec2 operator *(float s, Vec2 a) => new(a.X * s, a.Y * s);
    public static Vec2 operator /(Vec2 a, float s) => new(a.X / s, a.Y / s);

    public float LengthSquared() => X * X + Y * Y;
    public float Length() => MathF.Sqrt(LengthSquared());

    public Vec2 Normalized()
    {
        var len = Length();
        return len > 1e-6f ? new Vec2(X / len, Y / len) : Zero;
    }

    public static float Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;

    public static float Distance(Vec2 a, Vec2 b) => (a - b).Length();

    public static float DistanceSquared(Vec2 a, Vec2 b) => (a - b).LengthSquared();

    public static Vec2 Lerp(Vec2 a, Vec2 b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return new Vec2(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    }

    public static Vec2 Rotate(Vec2 v, float angleRad)
    {
        if (MathF.Abs(angleRad) < 1e-6f) return v;
        var c = MathF.Cos(angleRad);
        var s = MathF.Sin(angleRad);
        return new Vec2(v.X * c - v.Y * s, v.X * s + v.Y * c);
    }
}

public static class Geometry2D
{
    public static bool CircleVsCircle(Vec2 centerA, float radiusA, Vec2 centerB, float radiusB, out Vec2 normal, out float penetration)
    {
        var delta = centerA - centerB;
        var distSq = delta.LengthSquared();
        var sumR = radiusA + radiusB;
        if (distSq >= sumR * sumR)
        {
            normal = Vec2.Zero;
            penetration = 0f;
            return false;
        }

        var dist = MathF.Sqrt(distSq);
        if (dist > 1e-6f)
        {
            normal = delta / dist;
            penetration = sumR - dist;
        }
        else
        {
            normal = Vec2.Up;
            penetration = sumR;
        }
        return true;
    }

    /// <summary>
    /// Resolves circle vs oriented bounding box by transforming into box-local space.
    /// Returns push-out normal in world space pointing out of the box toward the circle.
    /// </summary>
    public static bool CircleVsOrientedBox(
        Vec2 circleCenter,
        float radius,
        Vec2 boxCenter,
        float boxWidth,
        float boxHeight,
        float boxRotationRad,
        out Vec2 normal,
        out float penetration)
    {
        var halfW = boxWidth * 0.5f;
        var halfH = boxHeight * 0.5f;

        var rel = circleCenter - boxCenter;
        var localCenter = Vec2.Rotate(rel, -boxRotationRad);

        var clampedX = Math.Clamp(localCenter.X, -halfW, halfW);
        var clampedY = Math.Clamp(localCenter.Y, -halfH, halfH);
        var closest = new Vec2(clampedX, clampedY);
        var diff = localCenter - closest;
        var distSq = diff.LengthSquared();

        if (distSq > radius * radius)
        {
            normal = Vec2.Zero;
            penetration = 0f;
            return false;
        }

        Vec2 localNormal;
        if (distSq > 1e-8f)
        {
            var dist = MathF.Sqrt(distSq);
            localNormal = diff / dist;
            penetration = radius - dist;
        }
        else
        {
            // Circle center is inside the box; push out along minimum penetration axis.
            var dx = halfW - MathF.Abs(localCenter.X);
            var dy = halfH - MathF.Abs(localCenter.Y);
            if (dx < dy)
            {
                localNormal = new Vec2(localCenter.X >= 0f ? 1f : -1f, 0f);
                penetration = dx + radius;
            }
            else
            {
                localNormal = new Vec2(0f, localCenter.Y >= 0f ? 1f : -1f);
                penetration = dy + radius;
            }
        }

        normal = Vec2.Rotate(localNormal, boxRotationRad).Normalized();
        return true;
    }

    public static bool SegmentVsCircle(Vec2 p0, Vec2 p1, Vec2 center, float radius, out float tHit)
    {
        var d = p1 - p0;
        var f = p0 - center;
        var a = Vec2.Dot(d, d);
        if (a < 1e-8f)
        {
            tHit = 0f;
            return f.LengthSquared() <= radius * radius;
        }

        var b = 2f * Vec2.Dot(f, d);
        var c = Vec2.Dot(f, f) - radius * radius;
        var disc = b * b - 4f * a * c;
        if (disc < 0f)
        {
            tHit = 0f;
            return false;
        }

        disc = MathF.Sqrt(disc);
        var t1 = (-b - disc) / (2f * a);
        var t2 = (-b + disc) / (2f * a);

        if (t1 is >= 0f and <= 1f)
        {
            tHit = t1;
            return true;
        }
        if (t2 is >= 0f and <= 1f)
        {
            tHit = t2;
            return true;
        }
        if (t1 < 0f && t2 > 1f)
        {
            tHit = 0f;
            return true;
        }

        tHit = 0f;
        return false;
    }

    public static bool SegmentVsOrientedBox(
        Vec2 p0,
        Vec2 p1,
        Vec2 boxCenter,
        float boxWidth,
        float boxHeight,
        float boxRotationRad,
        float inflateRadius,
        out float tHit)
    {
        var lp0 = Vec2.Rotate(p0 - boxCenter, -boxRotationRad);
        var lp1 = Vec2.Rotate(p1 - boxCenter, -boxRotationRad);
        var halfW = boxWidth * 0.5f + inflateRadius;
        var halfH = boxHeight * 0.5f + inflateRadius;

        var dx = lp1.X - lp0.X;
        var dy = lp1.Y - lp0.Y;

        float tMin = 0f;
        float tMax = 1f;

        if (!ClipAxis(lp0.X, dx, -halfW, halfW, ref tMin, ref tMax) ||
            !ClipAxis(lp0.Y, dy, -halfH, halfH, ref tMin, ref tMax))
        {
            tHit = 0f;
            return false;
        }

        tHit = tMin;
        return true;
    }

    private static bool ClipAxis(float start, float dir, float min, float max, ref float tMin, ref float tMax)
    {
        if (MathF.Abs(dir) < 1e-8f)
        {
            return start >= min && start <= max;
        }

        var invD = 1f / dir;
        var t1 = (min - start) * invD;
        var t2 = (max - start) * invD;
        if (t1 > t2)
        {
            (t1, t2) = (t2, t1);
        }

        tMin = MathF.Max(tMin, t1);
        tMax = MathF.Min(tMax, t2);
        return tMin <= tMax;
    }
}
