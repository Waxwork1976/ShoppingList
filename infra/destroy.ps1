<#
.SYNOPSIS
  Deletes the resource group with everything in it (data included). Optionally removes the app registrations.
#>
#Requires -Version 7.0
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [Parameter(Mandatory)] [string]$ResourceGroup,
    [string]$AppName = 'Panier',
    [switch]$DeleteAppRegistrations
)
. (Join-Path $PSScriptRoot 'lib.ps1')
Assert-AzLogin | Out-Null

if ($PSCmdlet.ShouldProcess($ResourceGroup, 'Delete resource group and all data')) {
    Write-Step "Deleting $ResourceGroup"
    Invoke-Az group delete --name $ResourceGroup --yes | Out-Null
    Write-Host '   Note: the AI Foundry resource is soft-deleted; purge it with "az cognitiveservices account purge" to reuse its name.'
}
if ($DeleteAppRegistrations -and $PSCmdlet.ShouldProcess($AppName, 'Delete app registrations')) {
    foreach ($n in @($AppName, "$AppName-github-deploy")) {
        $app = Invoke-Az ad app list --display-name $n --query '[0]'
        if ($app) { Invoke-Az ad app delete --id $app.id | Out-Null; Write-Host "   Deleted app registration $n" }
    }
}
