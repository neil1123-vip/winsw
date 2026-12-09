# WinSW extensions

Starting from WinSW 2.0, the wrapper provides an internal extension engine and several extensions.
These extensions allow to alter the behavior of the Windows service in order to setup the required service environment.

## Available extensions

* Shared directory mapping is built into WinSW 3.x. Configure it with [`<sharedDirectoryMapping>`](../xml-config-file.md#shareddirectorymapping) to map shared drives before starting the executable.

## Developer guide

In the current versions of WinSW the extension does not support inclusion of external extension DLLs.

### Adding external extensions

External extension DLLs are not loaded dynamically. Extensions must be compiled into a custom WinSW build before publishing the self-contained executable.

Generic extension creation guideline:

* Extension DLL should reference the `WinSWCore` library.
* The extension should extend the `AbstractWinSWExtension` class.
* The extension then can override event handlers offered by the upper class.
* The extension should implement the configuration parsing from the `XmlNode`.
* The extension should support disabling from the configuration file.

WinSW engine will automatically locate your extension using the class name in the [XML configuration file](../xml-config-file.md).
See configuration samples provided for the extensions in the core.
For extensions from external DLLs, the `className` field should also specify the assembly name.
It can be done via fully qualified class name or just by the `${CLASS_NAME}, ${ASSEMBLY_NAME}` declaration.

Please note that in the current versions of WinSW the binary compatibility of extension APIs **is not guaranteed**.
