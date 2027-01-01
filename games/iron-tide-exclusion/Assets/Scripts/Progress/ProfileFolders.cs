using System;
using System.IO;

public static class ProfileFolders
{
    public const string Product="铁潮禁区";
    public const string Project="Iron Tide Exclusion";

    internal static string Location(string productPath,string section,bool diagnostic)
    {
        if(string.IsNullOrWhiteSpace(productPath)) throw new InvalidOperationException("Missing persistent data path.");
        if(section!="Settings" && section!="Records") throw new ArgumentException("Unknown profile section",nameof(section));
        string root=Path.GetFullPath(productPath);
        return Path.Combine(diagnostic ? Path.Combine(root,"QA") : root,section);
    }
}
