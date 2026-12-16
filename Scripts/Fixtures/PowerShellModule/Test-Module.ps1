# Builder runs this after it imports the module. It fails the pack when the module cannot call the library.
$greeting = Get-Greeting -Name 'Ada'
if ($greeting -ne 'Hello, Ada!') { throw "Unexpected greeting: $greeting" }
