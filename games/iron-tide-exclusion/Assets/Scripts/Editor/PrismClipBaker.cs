using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Unity-native quaternion curves retain the FBX bind transforms at both ends.
public static class PrismClipBaker
{
#pragma warning disable CS0649 // Data supplied by the reviewed Blender export.
    [Serializable] private struct Key { public float t; public Vector3 p; public Quaternion q; }
    [Serializable] private struct Track { public string name; public Key[] keys; }
    [Serializable] private struct Document { public int version; public Track[] tracks; }
#pragma warning restore CS0649


    public static AnimationClip Bake(Transform gun, Dictionary<string,Transform> nodes, bool heavy,
        string outputName = null)
    {
        string name = heavy ? "CalderaReload" : "PrismReload";
        // The M6 shares palm movements with the P7. Its animation bindings
        // point to a different FBX hierarchy and must have their own asset.
        string Target = "Assets/Art/Integrated/"+(outputName ?? name)+".anim";
        string pathToTake = "Assets/Art/Armory/" + (heavy ? "Caldera/" : "") + name + ".json";
        var source = AssetDatabase.LoadAssetAtPath<TextAsset>(pathToTake);
        if (!source) throw new InvalidOperationException("Missing Prism reload take");
        var data = JsonUtility.FromJson<Document>(source.text);
        if (data.version != 1 || data.tracks == null || data.tracks.Length < 18)
            throw new InvalidOperationException("Incomplete hand take");
        var curves = new List<AnimationCurve>(80);
        var bindings = new List<EditorCurveBinding>(80);
        var unique = new HashSet<string>();
        foreach (var track in data.tracks)
        {
            if (!unique.Add(track.name) || track.keys == null || track.keys.Length < 3 || !nodes.TryGetValue(track.name,out var bone))
                throw new InvalidOperationException("Reload bone not found or repeated " + track.name);
            bool translate = track.name == "SupportHand" || track.name == "Magazine";
            string path = AnimationUtility.CalculateTransformPath(bone,gun);
            var rotation = Quaternion.Inverse(gun.rotation) * bone.rotation;
            var map = bone.localRotation * Quaternion.Inverse(rotation);
            var channels = new Keyframe[translate ? 7 : 4][];
            for (int i=0;i<channels.Length;++i) channels[i] = new Keyframe[track.keys.Length];
            for (int i=0;i<track.keys.Length;++i)
            {
                var key = track.keys[i];
                if (key.t < 0 || key.t > 1 || !float.IsFinite(key.t) || (i>0 && track.keys[i-1].t >= key.t)
                    || Mathf.Abs(Quaternion.Dot(key.q,key.q)-1f)>.001f || key.p.sqrMagnitude > .7f)
                    throw new InvalidOperationException("Invalid movement on " + track.name);
                Quaternion q = map * key.q * rotation;
                for(int j=0;j<4;j++) channels[j][i] = new Keyframe(key.t,q[j]);
                if (!translate) continue;
                Vector3 p = bone.localPosition + bone.parent.InverseTransformVector(gun.TransformVector(key.p));
                for (int j=0;j<3;j++) channels[j+4][i] = new Keyframe(key.t,p[j]);
            }
            if (track.keys[0].t != 0 || track.keys[track.keys.Length-1].t != 1f)
                throw new InvalidOperationException("Inexact clip range " + track.name);
            for(int i=0;i<channels.Length;i++)
            {
                string channel = i<4 ? "m_LocalRotation." + "xyzw"[i] : "m_LocalPosition." + "xyz"[i-4];
                bindings.Add(EditorCurveBinding.FloatCurve(path,typeof(Transform),channel));
                var curve = new AnimationCurve(channels[i]);
                for (int j=0;j<curve.length;++j) curve.SmoothTangents(j,0f);
                curves.Add(curve);
            }
        }
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Target);
        if (clip == null) { clip = new AnimationClip { name = outputName ?? name }; AssetDatabase.CreateAsset(clip,Target); }
        clip.ClearCurves();
        clip.frameRate = 100f;
        AnimationUtility.SetEditorCurves(clip,bindings.ToArray(),curves.ToArray());
        clip.EnsureQuaternionContinuity();
        EditorUtility.SetDirty(clip);
        Debug.Log($"ARMORY_CLIP {clip.name} tracks={unique.Count} curves={curves.Count} duration={clip.length:F3}");
        return clip;
    }
}
