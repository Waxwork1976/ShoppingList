<#
.SYNOPSIS
  Deploys updates: infrastructure (Bicep), the API and the website. Used by GitHub Actions and by hand.

.EXAMPLE
  ./infra/deploy.ps1 -ResourceGroup rg-panier -AuthClientId <app-id> -AllowedUsers "colin@outlook.com"
  ./infra/deploy.ps1 -ResourceGroup rg-panier -AuthClientId <app-id> -Only web
#>
#Requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ResourceGroup,
    [Parameter(Mandatory)] [string]$AuthClientId,
    [string]$AllowedUsers = '',
    [string]$Location = 'switzerlandnorth',
    [string]$NamePrefix = 'panier',
    [string]$AiLocation = 'swedencentral',
    [string]$AllowedTenants = '',
    [bool]$CosmosFreeTier = $true,
    [string]$AiModelName = 'gpt-5-nano',
    [string]$AiModelVersion = '2025-08-07',
    [string]$AiDeploymentSku = 'GlobalStandard',
    [string]$DeployerPrincipalId = '',
    [ValidateSet('all', 'infra', 'api', 'web')] [string]$Only = 'all'
)
. (Join-Path $PSScriptRoot 'lib.ps1')
Assert-AzLogin | Out-Null

if ($Only -in 'all', 'infra') {
    if (-not $AllowedUsers) { throw '-AllowedUsers is required to deploy the infrastructure.' }
    $outputs = Deploy-Infrastructure -ResourceGroup $ResourceGroup -Location $Location -AuthClientId $AuthClientId `
        -AllowedUsers $AllowedUsers -NamePrefix $NamePrefix -AiLocation $AiLocation -AllowedTenants $AllowedTenants `
        -CosmosFreeTier $CosmosFreeTier -AiModelName $AiModelName -AiModelVersion $AiModelVersion -AiDeploymentSku $AiDeploymentSku `
        -DeployerPrincipalId $DeployerPrincipalId
}
else { $outputs = Get-Outputs $ResourceGroup }

if ($Only -in 'all', 'api') { Publish-Api -ResourceGroup $ResourceGroup -FunctionApp $outputs.FunctionApp }
if ($Only -in 'all', 'web') { Publish-Web -Outputs $outputs -AuthClientId $AuthClientId }

Write-Step 'Done'
Write-Host "   Website : $($outputs.WebUrl)"
Write-Host "   API     : $($outputs.ApiBaseUrl)"
