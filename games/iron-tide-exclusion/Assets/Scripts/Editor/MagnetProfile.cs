using System;
using UnityEditor;
using UnityEngine;

public static class MagnetProfile
{
    [MenuItem("Iron Tide/Weapons/Install M6 profile")]
    public static void Install()
    {
        const string folder="Assets/Resources/Station/";
        const string path=folder+"MagnetSpec.asset";
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(folder+"Magnet.prefab");
        if(!prefab || !prefab.GetComponent<PrismActuator>())
            throw new InvalidOperationException("The M6 assembly and actuator must be imported before its profile.");
        var spec=AssetDatabase.LoadAssetAtPath<WeaponProfile>(path);
        bool create=!spec;
        if(create)spec=ScriptableObject.CreateInstance<WeaponProfile>();
        spec.displayName="磁轨";
        spec.designation="MAGNET  /  M6";
        spec.viewModel=prefab;
        spec.hipPosition=new Vector3(.188f,-.208f,.318f);
        spec.aimPosition=new Vector3(0,-.125f,.294f);
        spec.reloadOffset=new Vector3(-.008f,.056f,.057f);
        spec.reloadEuler=new Vector3(-9,-13,-26);
        spec.capacity=5;
        spec.startingReserve=20;
        spec.interval=.66f;
        spec.reloadSeconds=2.15f;
        spec.damage=162;
        spec.falloffStart=85;
        spec.reach=90;
        spec.spread=0;
        spec.projectiles=1;
        spec.noiseRadius=31;
        spec.recoil=2.12f;
        spec.trail=new Color(.24f,.86f,1);
        if(create)AssetDatabase.CreateAsset(spec,path);
        else EditorUtility.SetDirty(spec);
        AssetDatabase.SaveAssetIfDirty(spec);
    }
}
