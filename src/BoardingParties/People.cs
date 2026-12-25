using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using SeaPower;
using UnityEngine;

namespace BoardingParties;

/// <summary>
/// The men who are seen: figures read from the mod's "people" folder (one mesh per posture, one texture per uniform), about 1,500
/// triangles each. Uniforms: nato, wp, pir (modern teams, pirates), uk, fr (sailors of 1800), hop (hoplites). A man changes posture by changing mesh.
/// </summary>
internal static class People
{
	private static readonly Dictionary<string, Mesh> Meshes = new Dictionary<string, Mesh>();

	private static readonly Dictionary<string, Texture2D> Skins = new Dictionary<string, Texture2D>();

	private static readonly Dictionary<string, Material> Paints = new Dictionary<string, Material>();

	private static readonly HashSet<string> Read = new HashSet<string>();

	private static Texture2D _spec;

	private static string Folder => Path.Combine(Path.GetDirectoryName(typeof(People).Assembly.Location) ?? "", "people");

	public static void Reset()
	{
		foreach (Material m in Paints.Values)
		{
			if (m != null)
			{
				UnityEngine.Object.Destroy(m);
			}
		}
		Paints.Clear();
	}

	/// <summary>File: "BPM1", count; for each mesh its name, vertices (position, normal, uv: 8 floats, metres) and 16-bit triangles.</summary>
	private static void Load(string uniform)
	{
		if (!Read.Add(uniform))
		{
			return;
		}
		try
		{
			using (BinaryReader r = new BinaryReader(File.OpenRead(Path.Combine(Folder, "bp_" + uniform + ".mesh"))))
			{
				if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BPM1")
				{
					throw new InvalidDataException("not a BPM1 file");
				}
				int n = r.ReadInt32();
				for (int i = 0; i < n; i++)
				{
					string name = Encoding.ASCII.GetString(r.ReadBytes(r.ReadInt32()));
					int nv = r.ReadInt32(), ni = r.ReadInt32();
					Vector3[] v = new Vector3[nv], no = new Vector3[nv];
					Vector2[] uv = new Vector2[nv];
					for (int k = 0; k < nv; k++)
					{
						v[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()) * Util.M2U;
						no[k] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
						uv[k] = new Vector2(r.ReadSingle(), r.ReadSingle());
					}
					int[] t = new int[ni];
					for (int k = 0; k < ni; k++)
					{
						t[k] = r.ReadUInt16();
					}
					Mesh m = new Mesh { name = "BP_" + name, vertices = v, normals = no, uv = uv, triangles = t };
					m.RecalculateTangents();
					m.RecalculateBounds();
					m.UploadMeshData(markNoLongerReadable: true);
					Meshes[name] = m;
				}
			}
			byte[] png = File.ReadAllBytes(Path.Combine(Folder, "bp_" + uniform + ".png"));
			Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, mipChain: true) { name = "bp_" + uniform, anisoLevel = 4 };
			MethodInfo load = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule").GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]) });
			load.Invoke(null, new object[] { tex, png });
			Skins[uniform] = tex;
			Plugin.Log($"People: {uniform} read, texture {tex.width} x {tex.height}");
		}
		catch (Exception ex)
		{
			Plugin.Log($"People: {uniform} not read ({ex.GetType().Name}: {ex.Message})");
		}
	}

	/// <summary>A material of the ship's own kind (same shader and lighting) with the uniform's texture.</summary>
	private static Material Paint(string uniform, ObjectBase like)
	{
		if (Paints.TryGetValue(uniform, out Material m) && m != null)
		{
			return m;
		}
		Load(uniform);
		if (!Skins.TryGetValue(uniform, out Texture2D tex))
		{
			return null;
		}
		foreach (UnityEngine.Renderer r in like.GetComponentsInChildren<UnityEngine.Renderer>(includeInactive: true))
		{
			Material s = r is MeshRenderer ? r.sharedMaterial : null;
			if (s == null || !s.HasProperty("_Color") || !s.HasProperty("_MainTex") || s.renderQueue >= 2500)
			{
				continue;
			}
			m = new Material(s) { name = "BP_" + uniform };
			m.SetTexture("_MainTex", tex);
			m.SetTextureOffset("_MainTex", Vector2.zero);
			m.SetTextureScale("_MainTex", Vector2.one);
			m.SetColor("_Color", new Color(0.62f, 0.62f, 0.62f, 1f));
			if (m.HasProperty("_BumpMap"))
			{
				m.SetTexture("_BumpMap", null);
			}
			if (m.HasProperty("_SpecTex"))
			{
				if (_spec == null)
				{
					_spec = new Texture2D(2, 2);
					Color c = new Color(0.10f, 0.10f, 0.10f, 0.25f);
					_spec.SetPixels(new[] { c, c, c, c });
					_spec.Apply();
				}
				m.SetTexture("_SpecTex", _spec);
			}
			Paints[uniform] = m;
			return m;
		}
		return null;
	}

	/// <summary>null when the figures cannot be shown.</summary>
	public static Man New(string uniform, string pose, ObjectBase like, UnityEngine.Transform parent = null)
	{
		Material m = Paint(uniform, like);
		if (m == null)
		{
			return null;
		}
		GameObject g = new GameObject("BP_man");
		Man man = new Man { G = g, T = g.transform, Uniform = uniform, Filter = g.AddComponent<MeshFilter>() };
		g.AddComponent<MeshRenderer>().sharedMaterial = m;
		if (parent != null)
		{
			g.transform.SetParent(parent, worldPositionStays: false);
			// ships are not scaled; if one is, the men keep their size
			float s = parent.lossyScale.x;
			if (s > 1e-4f)
			{
				g.transform.localScale = Vector3.one / s;
			}
		}
		man.Pose(pose);
		return man;
	}

	internal sealed class Man
	{
		public GameObject G;

		public UnityEngine.Transform T;

		public string Uniform;

		public MeshFilter Filter;

		private string _pose;

		public void Pose(string pose)
		{
			if (pose != _pose && Meshes.TryGetValue(Uniform + "_" + pose, out Mesh m))
			{
				_pose = pose;
				Filter.sharedMesh = m;
			}
		}

		public void Show(bool on)
		{
			if (G != null && G.activeSelf != on)
			{
				G.SetActive(on);
			}
		}

		public void Kill()
		{
			if (G != null)
			{
				UnityEngine.Object.Destroy(G);
			}
			G = null;
		}
	}

	/// <summary>Modern teams: the uniform of the side.</summary>
	public static string Team(string nation)
	{
		string n = (nation ?? "").ToLowerInvariant();
		foreach (string s in new[] { "soviet", "ussr", "russia", "china", "prc", "poland", "ddr", "east", "vietnam", "korea_n", "north", "cuba", "bulgaria", "romania", "libya", "syria", "iraq", "angola", "ethiopia" })
		{
			if (n.Contains(s))
			{
				return "wp";
			}
		}
		return "nato";
	}

	/// <summary>Hoplites on the galleys, French or British sailors on the ships of 1800.</summary>
	public static string Old(ObjectBase ship)
	{
		string ini = "", n = "";
		try
		{
			ini = (ship._obp._objectIniName ?? "").ToLowerInvariant();
			n = (ship.getNation() ?? "").ToLowerInvariant();
		}
		catch
		{
		}
		if (ini.Contains("trireme") || ini.StartsWith("grc_") || !Parties.Of(ship).Sail && !SailLink.HasCrew(ship))
		{
			return "hop";
		}
		return ini.StartsWith("fra_") || ini.StartsWith("spa_") || ini.StartsWith("esp_") || !ini.StartsWith("gbr_") && (n.Contains("france") || n.Contains("spain")) ? "fr" : "uk";
	}
}
