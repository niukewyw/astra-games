using System;

/// <summary>Helios main hall. Pressure and service bays have fitted return edges.</summary>
internal static class HabArt
{
    internal static void Import(Action<string,string,int,bool,float,float> convert)
    {
        if (convert == null) throw new ArgumentNullException(nameof(convert));
        void Bay(string suffix,int minimumTriangles,float h=5.4234f)
        {
            string name = "FoundryHab" + suffix;
            convert("Assets/Art/Foundry/" + name + ".fbx",name,minimumTriangles,false,h-.0009f,h+.0009f);
        }

        // Service points carry the independent cabinet prefab at its authored pivot.
        Bay("Trauma",22600);
        Bay("Power",19700);
        Bay("Air",14500);
        Bay("Rescue",14000);
        Bay("West",13500);
        Bay("East",12500);
        Bay("Server",18500);
        Bay("South",11600);
        Bay("Workshop",13100,5.4988f);
        Bay("Pressure",15300,5.4988f);
        Bay("Intake",16700,5.4988f);
        Bay("Bottles",16400,5.4988f);
        Bay("Lifter",12000,5.4988f);
        Bay("JoistW",13500,1.0948f);
        Bay("JoistE",13500,1.0948f);
        Bay("Caps",16500,1.0188f);
    }
}
