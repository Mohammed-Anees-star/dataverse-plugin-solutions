# Plugin Deployment Guide

## Step-by-Step: From Code to Dataverse

### 1. Visual Studio Setup

```xml
<!-- Halyse.Dataverse.Plugins.csproj -->
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net462</TargetFramework>  <!-- D365 requires .NET 4.6.2 -->
    <AssemblyName>Halyse.Dataverse.Plugins</AssemblyName>
    <Version>2.0.0.0</Version>
    <!-- Sign the assembly — required for Dataverse Sandbox -->
    <SignAssembly>true</SignAssembly>
    <AssemblyOriginatorKeyFile>Halyse.Plugins.snk</AssemblyOriginatorKeyFile>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Microsoft.CrmSdk.CoreAssemblies" Version="9.0.2.52" />
  </ItemGroup>
</Project>
```

### 2. Sign the Assembly

Dataverse requires signed assemblies for Sandbox isolation mode:

```bash
# Generate a strong name key
sn -k Halyse.Plugins.snk

# Or in Visual Studio:
# Project Properties → Signing → Sign the assembly → New Key File
```

### 3. Build in Release Mode

```bash
dotnet build --configuration Release
# Output: bin/Release/net462/Halyse.Dataverse.Plugins.dll
```

### 4. Register Assembly in Plugin Registration Tool

1. Download **Plugin Registration Tool** from XrmToolBox or NuGet:
   ```
   pac tool prt
   ```

2. Connect to your environment:
   ```
   https://yourorg.crm.dynamics.com
   ```

3. **Register → Register New Assembly**
   - Browse to `bin/Release/net462/Halyse.Dataverse.Plugins.dll`
   - Isolation Mode: **Sandbox** (required for online environments)
   - Location: **Database** (stores DLL in Dataverse, not server filesystem)
   - Click **Register Selected Plugins**

### 5. Register Steps

For each plugin class, register a **Step**:

| Field | Value |
|-------|-------|
| Message | Create / Update / Delete / Win / etc. |
| Primary Entity | account / opportunity / incident |
| Stage | 20 (Pre-Operation) or 40 (Post-Operation) |
| Execution Mode | Synchronous or Asynchronous |
| Rank | Order among multiple plugins on same step (1 = first) |
| Filtering Attributes | Only for Update — comma-separated field names |
| Unsecure Configuration | Plugin-specific config (visible to anyone) |
| Secure Configuration | Encrypted config (API keys, endpoints) |

### 6. Register Pre/Post Images

For Update steps that need "before" values:

1. Select the Update step → **Register New Image**
2. Image Type: **Pre Image**
3. Name/Alias: `PreImage` (must match what your code uses)
4. Attributes: comma-separated list of fields to include

> ⚠️ Only include fields you actually USE in the plugin.
> Registering all attributes (`*`) wastes memory and slows every update.

### 7. Add Assembly to Solution

To include the plugin in your Dataverse solution (for ALM/deployment):

1. **Maker Portal** → Solutions → Your Solution
2. **Add Existing** → Developer → Plug-in Assembly
3. Select `Halyse.Dataverse.Plugins`
4. Also add the **SDK Message Processing Steps** (the registered steps)

### 8. Export and Deploy to Other Environments

```bash
# Using PAC CLI (Power Platform CLI)
pac solution export --name YourSolution --path ./export --managed false
pac solution import --path ./export/YourSolution.zip --environment <target-env-url>
```

---

## Updating an Existing Plugin

1. Make code changes
2. Build in Release mode
3. In PRT: **Update** the assembly (not re-register)
   - Select the assembly → **Update**
   - Browse to the new DLL
4. No need to re-register steps (they stay linked to the assembly)

---

## Common Registration Mistakes

| Mistake | Symptom | Fix |
|---------|---------|-----|
| Missing Pre-Image | `preImage` is null in Update plugins | Register Pre-Image in PRT |
| Wrong attribute in Pre-Image | Value is null when you expect it | Add the field to Pre-Image attribute list |
| No Filtering Attributes on Update | Plugin fires on every update | Add filtering attributes |
| Forgot to sign the assembly | "Assembly must be signed" error | Generate .snk file and sign |
| Synchronous on expensive operations | Form saves very slowly | Switch to Asynchronous |
| Not handling depth | Infinite plugin loops | Check `context.Depth > MaxDepth` |
