// The structs, Time and Input of UnityEngine that scripts get, written from the scripting API of 6000.0. Enough of the arithmetic for the tests, here and of the package.
using System;

namespace UnityEngine
{
	public struct Vector2
	{
		public float x, y;
		public Vector2(float x, float y) { this.x = x; this.y = y; }
		public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
		public float sqrMagnitude { get { return x * x + y * y; } }
		public Vector2 normalized { get { return this / magnitude; } }
		public static Vector2 zero { get { return new Vector2(0, 0); } }
		public static Vector2 one { get { return new Vector2(1, 1); } }
		public static Vector2 up { get { return new Vector2(0, 1); } }
		public static Vector2 right { get { return new Vector2(1, 0); } }
		public static float Distance(Vector2 a, Vector2 b) { return (a - b).magnitude; }
		public static float Dot(Vector2 lhs, Vector2 rhs) { return lhs.x * rhs.x + lhs.y * rhs.y; }
		public static float Angle(Vector2 from, Vector2 to) { return 0; }
		public static Vector2 Lerp(Vector2 a, Vector2 b, float t) { return a + (b - a) * t; }
		public static Vector2 MoveTowards(Vector2 current, Vector2 target, float maxDistanceDelta) { return target; }
		public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
		public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
		public static Vector2 operator *(Vector2 a, float d) { return new Vector2(a.x * d, a.y * d); }
		public static Vector2 operator /(Vector2 a, float d) { return new Vector2(a.x / d, a.y / d); }
	}

	public struct Vector3
	{
		public float x, y, z;
		public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
		public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
		public float sqrMagnitude { get { return x * x + y * y + z * z; } }
		public Vector3 normalized { get { return this / magnitude; } }
		public static Vector3 zero { get { return new Vector3(0, 0, 0); } }
		public static Vector3 one { get { return new Vector3(1, 1, 1); } }
		public static Vector3 up { get { return new Vector3(0, 1, 0); } }
		public static Vector3 down { get { return new Vector3(0, -1, 0); } }
		public static Vector3 left { get { return new Vector3(-1, 0, 0); } }
		public static Vector3 right { get { return new Vector3(1, 0, 0); } }
		public static Vector3 forward { get { return new Vector3(0, 0, 1); } }
		public static Vector3 back { get { return new Vector3(0, 0, -1); } }
		public static float Distance(Vector3 a, Vector3 b) { return (a - b).magnitude; }
		public static float Dot(Vector3 lhs, Vector3 rhs) { return lhs.x * rhs.x + lhs.y * rhs.y + lhs.z * rhs.z; }
		public static Vector3 Cross(Vector3 a, Vector3 b) { return new Vector3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x); }
		public static float Angle(Vector3 from, Vector3 to) { return 0; }
		public static Vector3 Lerp(Vector3 a, Vector3 b, float t) { return a + (b - a) * t; }
		public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDistanceDelta) { return target; }
		public static Vector3 operator +(Vector3 a, Vector3 b) { return new Vector3(a.x + b.x, a.y + b.y, a.z + b.z); }
		public static Vector3 operator -(Vector3 a, Vector3 b) { return new Vector3(a.x - b.x, a.y - b.y, a.z - b.z); }
		public static Vector3 operator *(Vector3 a, float d) { return new Vector3(a.x * d, a.y * d, a.z * d); }
		public static Vector3 operator *(float d, Vector3 a) { return a * d; }
		public static Vector3 operator /(Vector3 a, float d) { return new Vector3(a.x / d, a.y / d, a.z / d); }
	}

	public struct Quaternion
	{
		public float x, y, z, w;
		public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
		public static Quaternion identity { get { return new Quaternion(0, 0, 0, 1); } }
		public Vector3 eulerAngles { get { return new Vector3(x, y, z); } set { x = value.x; y = value.y; z = value.z; } }
		public static Quaternion Euler(float x, float y, float z) { return new Quaternion(x, y, z, 1); }
		public static Quaternion Euler(Vector3 euler) { return Euler(euler.x, euler.y, euler.z); }
		public static Quaternion AngleAxis(float angle, Vector3 axis) { return Euler(axis * angle); }
		public static Quaternion LookRotation(Vector3 forward) { return new Quaternion(forward.x, forward.y, forward.z, 2); }
		public static Quaternion LookRotation(Vector3 forward, Vector3 upwards) { return new Quaternion(forward.x, forward.y, forward.z, 3); }
		public static Quaternion Slerp(Quaternion a, Quaternion b, float t) { return b; }
		public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDegreesDelta) { return to; }
		public static float Angle(Quaternion a, Quaternion b) { return 0; }
		public static Quaternion Inverse(Quaternion rotation) { return rotation; }
		public static Quaternion operator *(Quaternion a, Quaternion b) { return b; }
		public static Vector3 operator *(Quaternion rotation, Vector3 point) { return point; }
	}

	public struct Color
	{
		public float r, g, b, a;
		public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
		public Color(float r, float g, float b) : this(r, g, b, 1) { }
		public static Color white { get { return new Color(1, 1, 1); } }
		public static Color black { get { return new Color(0, 0, 0); } }
		public static Color red { get { return new Color(1, 0, 0); } }
		public static Color green { get { return new Color(0, 1, 0); } }
		public static Color blue { get { return new Color(0, 0, 1); } }
		public static Color yellow { get { return new Color(1, 1, 0); } }
		public static Color gray { get { return new Color(0.5f, 0.5f, 0.5f); } }
		public static Color clear { get { return new Color(0, 0, 0, 0); } }
		public static Color Lerp(Color a, Color b, float t) { return b; }
	}

	public enum Space { World, Self }

	public static class Time
	{
		public static float deltaTime { get; set; } = 0.25f;
		public static float unscaledDeltaTime { get { return deltaTime; } }
		public static float fixedDeltaTime { get; set; } = 0.02f;
		public static float time { get; set; }
		public static float realtimeSinceStartup;
		public static float timeScale { get; set; } = 1;
		public static int frameCount { get; set; }
	}

	public static class Input
	{
		public static string Down = "";
		public static float GetAxis(string axisName) { return axisName == "Horizontal" ? 0.5f : 0; }
		public static float GetAxisRaw(string axisName) { return GetAxis(axisName); }
		public static bool GetButton(string buttonName) { return Down == buttonName; }
		public static bool GetButtonDown(string buttonName) { return Down == buttonName; }
		public static bool GetButtonUp(string buttonName) { return false; }
		public static bool GetKey(string name) { return Down == name; }
		public static bool GetKeyDown(string name) { return Down == name; }
		public static bool GetKeyUp(string name) { return false; }
		public static bool GetMouseButton(int button) { return false; }
		public static bool GetMouseButtonDown(int button) { return false; }
		public static bool GetMouseButtonUp(int button) { return false; }
		public static Vector3 mousePosition { get { return new Vector3(10, 20, 0); } }
	}
}
