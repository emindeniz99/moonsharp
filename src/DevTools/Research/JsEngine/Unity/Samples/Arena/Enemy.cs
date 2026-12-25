using System;
using UnityEngine;

namespace JsEngine.Samples
{
	/// <summary>A class of the game that scripts use. A source generator writes the code for it: no reflection, and nothing to preserve for IL2CPP.</summary>
	[JsExport]
	public partial class Enemy : MonoBehaviour // partial makes it a little faster
	{
		public int Health { get; private set; } = 30;
		public float Speed = 2;
		public Vector3 Goal; // the middle

		public event Action<int> Damaged; // a script writes enemy.onDamaged(left => ..)

		public void Hit(int damage)
		{
			Health = Mathf.Max(0, Health - damage);

			if (Damaged != null)
				Damaged(Health);

			if (Health == 0)
				Destroy(gameObject);
		}

		[JsHidden]
		public void OnlyForCSharp() { }
	}
}
