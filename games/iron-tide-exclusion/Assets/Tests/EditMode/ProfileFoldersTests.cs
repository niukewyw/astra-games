using System;
using System.IO;
using NUnit.Framework;

public sealed class ProfileFoldersTests
{
    [TestCase("Settings")]
    [TestCase("Records")]
    public void ProductionAndDiagnosticFoldersAreSeparate(string section)
    {
        var path=Path.Combine(Path.GetTempPath(),ProfileFolders.Project,ProfileFolders.Product);
        Assert.That(ProfileFolders.Location(path,section,false),Is.EqualTo(Path.Combine(path,section)));
        Assert.That(ProfileFolders.Location(path,section,true),Is.EqualTo(Path.Combine(path,"QA",section)));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("../")]
    [TestCase("Other")]
    public void InvalidFoldersHaveNoStorageFallback(string section)
    {
        Assert.Throws<ArgumentException>(()=>ProfileFolders.Location(Path.GetTempPath(),section,false));
    }
}
