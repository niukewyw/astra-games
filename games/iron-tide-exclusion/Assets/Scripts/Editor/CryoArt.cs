using System;

/// <summary>Extra service hardware for R-04. Uses the station surface palette.</summary>
internal static class CryoArt
{
    internal static void Import(Action<string,string,int,bool,float,float> convert)
    {
        if (convert == null) throw new ArgumentNullException(nameof(convert));
        void Model(string suffix,int triangleFloor,float height)
        {
            string name="FoundryCryo"+suffix;
            convert("Assets/Art/Foundry/"+name+".fbx",name,triangleFloor,false,height-.0009f,height+.0009f);
        }

        // Heights account for 0.6 mm contact clearance above both deck skins.
        Model("Sill",3000,.0154f);
        Model("Scavenge",10500,1.2394f);
        Model("Purge",11000,1.2394f);
        Model("Fins",10200,1.2394f);
        Model("Cascade",15300,1.9994f);
        Model("Receiver",17000,1.9994f);
        // Fitted wall runs and their overhead service ways. Keep model scale at one.
        Model("Mixer",12600,5.3234f);
        Model("PlateBank",13000,5.3234f);
        Model("Laboratory",23300,5.3234f);
        Model("Bypass",10800,5.3234f);
        Model("Switchback",9800,5.3234f);
        Model("Return",7400,5.3234f);
        Model("RelayBus",14400,5.3234f);
        Model("Sieve",11100,5.3234f);
        Model("Riser",12000,5.2434f);
        Model("Throat",12500,5.2434f);
        Model("Arrester",10500,5.2434f);
        Model("Collector",14000,5.2434f);
        Model("Bleed",15400,5.2434f);
        Model("Jacket",10600,5.2434f);
        Model("SideBeam",6800,1.3444f);
        Model("Lintel",6200,1.2644f);
        Model("DrainArm",1200,.373f);
        Model("SyncArm",490,.232f);
    }
}
