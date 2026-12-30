# Stream Bundle

Paquete `.bundle` de instalación automática para **Civil 3D 2025, 2026 y 2027 (.NET 10)**.

El bundle incluye un binario por serie de Civil 3D (`Contents\R25.0`, `Contents\R25.1`, `Contents\R26.0`); el Autoloader elige el que corresponde al host según `PackageContents.xml`.

- **`install.bat`**: compila los tres sabores (`R25.0`, `R25.1`, `R26.0`) y copia `Stream.bundle` en `%APPDATA%\Autodesk\ApplicationPlugins\Stream.bundle`.
- **`uninstall.bat`**: elimina `Stream.bundle` de `%APPDATA%\Autodesk\ApplicationPlugins\`.
- **`package.bat`**: genera `dist\Stream.zip` listo para distribuir.
