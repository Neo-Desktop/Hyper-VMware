# PSScriptAnalyzer settings for the guest installers.
@{
    ExcludeRules = @(
        # The Windows installer must run on Windows PowerShell 2.0 (Windows 7). The CIM cmdlets need 3.0.
        'PSAvoidUsingWMICmdlet',
        # The installer is an interactive console tool. Colored status lines need Write-Host.
        'PSAvoidUsingWriteHost',
        # Script parameters that functions read through the script scope are reported as unused.
        'PSReviewUnusedParameter'
    )
}
