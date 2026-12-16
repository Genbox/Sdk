@{
    # Builder sets the version from the build.
    RootModule           = 'Genbox.Shell.psm1'
    ModuleVersion        = '0.0.0'
    GUID                 = '2c5d0f8e-7b1a-4e36-9d4f-61a8c3e0b7d2'
    Author               = 'Ian Qvist'
    Description          = 'Creates greetings from PowerShell.'
    PowerShellVersion    = '7.4'
    CompatiblePSEditions = @('Core')
    FunctionsToExport    = @('Get-Greeting')
    CmdletsToExport      = @()
    AliasesToExport      = @()
    PrivateData          = @{
        PSData = @{
            Tags       = @('greetings', 'examples')
            ProjectUri = 'https://github.com/Genbox/Shell'
            LicenseUri = 'https://github.com/Genbox/Shell/blob/main/LICENSE.txt'
        }
    }
}
