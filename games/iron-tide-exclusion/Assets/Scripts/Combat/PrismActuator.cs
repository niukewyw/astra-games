using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// The same normalized magazine phase drives the authored bones and the ammo transfer.
// Manual sampling keeps the pose in sync with pausing and frame rate changes.
[RequireComponent(typeof(Animator))]
public sealed class PrismActuator : MonoBehaviour
{
    [SerializeField] private AnimationClip reload;
    private PlayableGraph graph;
    private AnimationClipPlayable track;
    private float previous = -1f;
    private bool displayOnly;

    /// <summary>
    /// Calibrated weapon for a menu or workbench. The returned grip pivot is in
    /// metres with +Z forward and +Y up. Its complete, unmodified skeleton and
    /// moving parts remain available. The viewer owns the returned GameObject.
    /// </summary>
    public static Transform CreateDisplay(WeaponProfile profile,Transform parent)
    {
        if (!profile || !profile.viewModel) throw new System.ArgumentException("Display weapon is missing",nameof(profile));
        var host=new GameObject(profile.name+" Display");
        host.SetActive(false);
        host.transform.SetParent(parent,false);
        int layer=parent ? parent.gameObject.layer : 0;
        try
        {
            // Instantiate below an inactive root so Awake cannot open a graph.
            var instance=Instantiate(profile.viewModel,host.transform,false);
            var driver=instance.GetComponent<PrismActuator>();
            if(!driver) throw new System.InvalidOperationException("Weapon has no assembly");
            driver.displayOnly=true;
            driver.enabled=false;
            instance.GetComponent<Animator>().enabled=false;
            foreach(var node in host.GetComponentsInChildren<Transform>(true))
            {
                node.gameObject.layer=layer;
                if(node.name=="SupportHand" || node.name=="TriggerHand" || node.name=="Reticle")
                    node.gameObject.SetActive(false);
            }
            // Generic FBX import may reparent the skin separate from its bone root.
            foreach(var skin in host.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                skin.gameObject.SetActive(false);
            foreach(var part in host.GetComponentsInChildren<MeshRenderer>())
            {
                bool solid=part.sharedMaterial && part.sharedMaterial.renderQueue<3000;
                part.receiveShadows=solid;
                part.shadowCastingMode=solid ? UnityEngine.Rendering.ShadowCastingMode.On :
                    UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            host.SetActive(true);
            return host.transform;
        }
        catch
        {
            if(Application.isPlaying) Destroy(host);
            else DestroyImmediate(host);
            throw;
        }
    }
    public bool Ready => graph.IsValid() && track.IsValid();
#if UNITY_EDITOR
    public void SetClip(AnimationClip value) => reload = value;
    public void OpenForProbe() { if (!Ready) Awake(); }
    public void CloseForProbe() => OnDestroy();
#endif
    private void Awake()
    {
        if (displayOnly) return;
        if (!reload) throw new System.InvalidOperationException("Missing hand animation");
        var animator = GetComponent<Animator>();
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.applyRootMotion = false;
        graph = PlayableGraph.Create("Prism manipulation");
        graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        track = AnimationClipPlayable.Create(graph,reload);
        track.SetSpeed(0);
        var output = AnimationPlayableOutput.Create(graph,"Magazine and grip",animator);
        output.SetSourcePlayable(track);
        graph.Play();
        Sample(0);
    }

    public void Sample(float phase,bool force=false)
    {
        if ((!force && phase == previous) || !Ready) return;
        previous = phase;
        track.SetTime(Mathf.Clamp01(phase)*reload.length);
        graph.Evaluate(0);
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}
