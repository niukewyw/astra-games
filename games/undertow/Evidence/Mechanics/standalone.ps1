param([switch]$NoBuild,[string]$Scenario="suite",[ValidatePattern("^[A-Za-z0-9_-]+$")][string]$Channel="primary")
$ErrorActionPreference="Stop"
$proj=Resolve-Path (Join-Path $PSScriptRoot '../..')
# A Developer PowerShell for VS 2022 supplies both variables.
# CI can provide the same two paths without copying a toolchain into this project.
if (-not $env:VCToolsInstallDir -or -not $env:WindowsSdkDir -or -not $env:WindowsSDKVersion) {
    throw 'Run in Developer PowerShell with the MSVC x64 toolchain and a Windows 10/11 SDK.'
}
$ms=$env:VCToolsInstallDir.TrimEnd('\')
$kit=$env:WindowsSdkDir.TrimEnd('\')
$version=$env:WindowsSDKVersion.TrimEnd('\')
$build=Join-Path $proj 'Local/MechanicsCheck'
$null=New-Item -Path (Join-Path $PSScriptRoot 'Portable') -ItemType Directory -Force
if($Channel -ne 'primary'){$build=Join-Path $build $Channel}
$null=New-Item -Path $build -ItemType Directory -Force
if(!$NoBuild){
    $files='Chassis.h','WaterLoad.h','Dynamics.h','DriveSystem.h','Sounding.h','PoseControls.h','JointSolve.h','BearingPads.h','Chassis.cpp','DriveSystem.cpp','Carapace.cpp','WaterLoad.cpp','AbyssPose.cpp','Melee.cpp','Articulation.cpp','Dynamics.cpp','WetContact.cpp','Ballistics.cpp','Haul.cpp','Salvage.cpp','Sounding.cpp','Opponent.cpp','OperatorMotion.cpp','Tactical.h','SeaTrials.cpp','Tactical.cpp','Reservoir.h','Reservoir.cpp'
    foreach($unit in 'Instinct.h','Instinct.cpp'){
        if(Test-Path (Join-Path $proj "Source/Undertow/$unit")){
            $index=[array]::IndexOf($files,($unit -replace 'Instinct','Sounding'))
            if($index -lt 1){throw "Missing Sounding companion for $unit"}
            $files=$files[0..($index-1)]+@($unit)+$files[$index..($files.Length-1)]
        }
    }
    if(Test-Path (Join-Path $proj "Source/Undertow/HullContact.cpp")){
        $index=[array]::IndexOf($files,'Carapace.cpp')+1
        $files=$files[0..($index-1)]+@('HullContact.cpp')+$files[$index..($files.Length-1)]
    }
    if(Test-Path (Join-Path $proj "Source/Undertow/OceanState.cpp")){$files+='OceanState.cpp'}
    $src=[System.Text.StringBuilder]::new()


    $null=$src.AppendLine('#include "Portable.h"')
    $null=$src.AppendLine('#include <chrono>')
    $null=$src.AppendLine('namespace FMemory {inline void Memzero(void* Ptr,size_t Bytes){std::memset(Ptr,0,Bytes);}}')
    $null=$src.AppendLine('namespace FPlatformTime {inline double Seconds(){return std::chrono::duration<double>(std::chrono::steady_clock::now().time_since_epoch()).count();}}')
    $null=$src.AppendLine('namespace FMath {inline float RoundToFloat(float V){return std::floor(V+.5f);}}')
    $null=$src.AppendLine('#pragma warning(push)')
    $null=$src.AppendLine('#pragma warning(error : 4456 4457 4458)')
    foreach($name in $files){
        $s=Get-Content (Join-Path $proj "Source/Undertow/$name") -Raw
        if($name -eq 'DriveSystem.cpp'){$s=$s.Substring(0,$s.IndexOf('void FDuctDrive::Apply('))}
        if($name -eq 'Reservoir.cpp'){
            # Keep the CPU solver, adapt its array API and stop before RHI upload.
            $s=$s.Substring(0,$s.IndexOf('void FReservoir::Upload('))
            $s=$s.Replace('.SetNumZeroed(','.resize(').Replace('.GetData()', '.data()')
        }
        if($name -eq 'Sounding.h' -and $s.Contains('#include "WakeMemory.h"')){
            $memory=Get-Content -LiteralPath (Join-Path $proj 'Source/Undertow/WakeMemory.h') -Raw
            $s=$s.Replace('#include "WakeMemory.h"',$memory)
        }
        if($name -eq 'Sounding.cpp' -and $s.Contains('#include "WakeReading.inl"')){
            $reading=Get-Content -LiteralPath (Join-Path $proj 'Source/Undertow/WakeReading.inl') -Raw
            $s=$s.Replace('#include "WakeReading.inl"',$reading)
        }
        if($name -eq 'Carapace.cpp' -and $s.Contains('#include "HullContact.inl"')){
            $collision=Get-Content (Join-Path $proj 'Source/Undertow/HullContact.inl') -Raw
            $grip=Get-Content (Join-Path $proj 'Source/Undertow/GripContact.inl') -Raw
            $transit=Get-Content (Join-Path $proj 'Source/Undertow/TransitContact.inl') -Raw
            $sweep=Get-Content (Join-Path $proj 'Source/Undertow/SurfaceArc.inl') -Raw
            $transit=$transit.Replace('#include "SurfaceArc.inl"',$sweep)
            $collision=$collision.Replace('#include "TransitContact.inl"',$transit)
            $collision=$collision.Replace('#include "GripContact.inl"',$grip)
            $tether=Get-Content (Join-Path $proj 'Source/Undertow/TetherContact.inl') -Raw
            $collision=$collision.Replace('#include "TetherContact.inl"',$tether)
            $s=$s.Replace('#include "HullContact.inl"',$collision)
        }
        if($name -eq 'OceanState.cpp'){
            $bands=Get-Content (Join-Path $proj 'Source/Undertow/SeaSpectrum.inl') -Raw
            $s=$s.Replace('#include "SeaSpectrum.inl"',$bands)
        }
        $s=$s -replace '(?m)^(?:#include|#pragma).*$',''
        $null=$src.AppendLine(('#line 1 "{0}"' -f $name))
        $null=$src.AppendLine($s)
    }
    # Reuse the runtime bone setters and duct actuator on a geometry-only graph.
    $null=$src.AppendLine('#include "BoneMap.h"')
    $rig=Get-Content (Join-Path $proj "Source/Undertow/TideMotion.cpp") -Raw
    $first=$rig.IndexOf("namespace PoseHands")
    $last=$rig.IndexOf("void FTideStage::PoseRig(")
    $null=$src.AppendLine($rig.Substring($first,$last-$first))
    $null=$src.AppendLine($rig.Substring($rig.IndexOf("void FArticulation::Left(")))
    $engine=Get-Content (Join-Path $proj "Source/Undertow/DriveSystem.cpp") -Raw
    $first=$engine.IndexOf("void FDuctDrive::Apply(")
    $last=$engine.IndexOf("void FDuctDrive::Eject(")
    $null=$src.AppendLine($engine.Substring($first,$last-$first))
    $null=$src.AppendLine('#pragma warning(pop)')
    # Keep one shared CPU solver. A private scene replay can call TrialLab,
    # SweepFit, etc. without replacing Inspect.cpp or its default scenarios.
    $null=$src.AppendLine('#include "Inspect.cpp"')
    Set-Content -Path "$build/Model.cpp" -Value $src.ToString() -Encoding utf8
    $inc=@($PSScriptRoot,"$ms/include","$kit/Include/$version/ucrt","$kit/Include/$version/shared","$kit/Include/$version/um")|ForEach-Object { '/I"'+$_+'"' }
    $lib=@("$ms/lib/x64","$kit/Lib/$version/ucrt/x64","$kit/Lib/$version/um/x64")|ForEach-Object { '/LIBPATH:"'+$_+'"' }
    $cmd=@('/nologo','/std:c++20','/O2','/W3','/EHsc','/utf-8','/MT')+$inc+@('Model.cpp','/link','/STACK:16777216')+$lib
    $job=Start-Process -FilePath "$ms/bin/Hostx64/x64/cl.exe" -ArgumentList $cmd -WorkingDirectory $build -WindowStyle Hidden -RedirectStandardOutput "$build/compile.log" -RedirectStandardError "$build/errors.log" -PassThru
    if(!$job.WaitForExit(60000)){throw 'C++ check compile timeout'}
    if($job.ExitCode){Get-Content "$build/compile.log","$build/errors.log";exit $job.ExitCode}
}
if($Scenario -notmatch '^[A-Za-z0-9_-]+$'){throw 'Invalid diagnostic scenario name'}
$relative=if($Channel -eq 'primary'){'Local/MechanicsCheck'}else{"Local/MechanicsCheck/$Channel"}
$job=Start-Process -FilePath "$build/Model.exe" -ArgumentList @($Scenario,$relative) -WorkingDirectory $proj -WindowStyle Hidden -RedirectStandardOutput "$build/result.log" -RedirectStandardError "$build/runtime.log" -PassThru
$timeout=if($Scenario -match '^(deck|storm|drift)all(-\d+)?$'){3600000}elseif($Scenario -like 'fit*' -or $Scenario -in @('quick','rotor','clear','offsets','swordfit','support','suite')){1200000}else{120000}
if(!$job.WaitForExit($timeout)){throw "Standalone test timeout, child process $($job.Id) still active"}
Get-Content "$build/result.log","$build/runtime.log"
if($Scenario -match '^(frame|beast)0[123]$' -and !$job.ExitCode){
    Add-Type -AssemblyName System.Drawing
    $panels=Join-Path $PSScriptRoot "Portable"
    $null=New-Item -Path $panels -ItemType Directory -Force
    $plate=[System.Drawing.Bitmap]::FromFile("$build/$Scenario.bmp")
    try{$plate.Save("$panels/$Scenario.png",[System.Drawing.Imaging.ImageFormat]::Png)}
    finally{$plate.Dispose()}
}
exit $job.ExitCode
