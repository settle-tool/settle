# Releasing settle

The `release` workflow builds and tests the binaries and puts them in a draft release. You sign them on your own PC and approve the run, which checks them, zips them, attests them, publishes the release, and then publishes the schemas. The tag appears only when the release is published, so until then you can throw everything away and start over.

## Each release

Run the commands in PowerShell from the root of the repository, on master. They use version 0.1.0 as the example.

1. Set `VersionPrefix` in `src/Settle/Settle.csproj`, and push it to master.
2. Start the workflow, and wait until its `publish` job asks for approval. That takes about half an hour. Do not push changes to `.github/workflows` until the release is out, because GitHub then refuses to let the workflow publish an older commit.

   ```powershell
   gh workflow run release.yml --ref master
   ```

3. Download the binaries, and make copies to sign.

   ```powershell
   $dir = "$env:TEMP\settle-0.1.0"
   gh release download v0.1.0 --dir "$dir\unsigned"
   Copy-Item "$dir\unsigned" "$dir\signed" -Recurse
   ```

4. Sign both files in `$dir\signed`, with a timestamp.
5. Check them. Each must be what CI built plus a valid, timestamped signature, and the signer must be you.

   ```powershell
   'win-x64', 'win-arm64' | % { tools\release\Test-SignedBinary.ps1 -Unsigned "$dir\unsigned\settle-$_.exe" -Signed "$dir\signed\settle-$_.exe" }
   Get-AuthenticodeSignature "$dir\signed\*.exe" | Format-List Path, Status, SignerCertificate
   ```

6. Replace the files in the draft, and write its notes on GitHub.

   ```powershell
   gh release upload v0.1.0 "$dir\signed\settle-win-x64.exe" "$dir\signed\settle-win-arm64.exe" --clobber
   ```

7. Approve the run: open it on GitHub, choose **Review deployments**, then **Approve and deploy**. It can wait for up to 30 days. The run then replaces each binary in the draft with a zip that holds it as `settle.exe`, and publishes the release.
8. Check what users get: the zips and their attestation, and that <https://settle-tool.github.io/schemas/windows-user/v1.json> has this release's keys. GitHub Pages can take a few minutes.

   ```powershell
   gh release download v0.1.0 --dir "$dir\released"
   'win-x64', 'win-arm64' | % { gh attestation verify "$dir\released\settle-$_.zip" --repo settle-tool/settle }
   ```

9. Submit to winget, which needs the published files. For the first release, use the command below. The package is `settle-tool.settle`, each zip holds a portable `settle.exe`, and its command alias is `settle`. Say yes to changing the optional locale fields, and set `Moniker` to `settle`, so that `winget install settle` finds it. Later releases use `wingetcreate update`.

   ```powershell
   wingetcreate new https://github.com/settle-tool/settle/releases/download/v0.1.0/settle-win-x64.zip https://github.com/settle-tool/settle/releases/download/v0.1.0/settle-win-arm64.zip
   ```

**Not happy with it?** Before approving, reject the run and delete the draft with `gh release delete v0.1.0`, and `$dir` on your PC. There is no tag to remove, and the same version can be used again.

**A job failed?** If `publish` failed, nothing was released: put the signed files in the draft again (step 6), because the job may already have removed them, and re-run the job, which asks for approval again. If only `schemas` failed, the release is out; re-run that job.

## After the first release

The README was written before anything was published, so it needs one last pass. `RELEASE` comments mark the places.

1. Once the schemas are published, open a settings file with a `$schema` line in VS Code, and check that it suggests keys. The README says to add `https://settle-tool.github.io/` to `json.schemaDownload.trustedDomains` if VS Code does not download the schema; correct that if it works differently.
2. Once winget has accepted the package, install it from a terminal opened with "Run as administrator". Then check, in a new terminal, that the command is `settle` and comes from `C:\Program Files\WinGet\Links`. Check too that `winget show settle` finds it by its moniker.

   ```powershell
   winget install --id settle-tool.settle --exact --scope machine
   ```

   ```powershell
   settle --version
   (Get-Command settle).Source
   ```

3. Delete the "not released yet" note and the `RELEASE` comments from the README, and this section from here.

## Setting up, once

1. Allow deploy keys in the organization, which new organizations do not: in the organization's **Settings** > **Member privileges** > **Deploy keys**, choose **Enabled**, then **Save**.
2. In the settle repository's **Settings** > **Environments**, create `release`. Turn on **Required reviewers** and add yourself, leave **Prevent self-review** off, and save. Under **Deployment branches and tags**, choose **Selected branches and tags** and add the branch `master`.
3. Create a second environment, `schemas`, with the same branch rule and no reviewers.
4. Create the key that lets the workflow push to the site's repository. Press Enter twice when asked for a passphrase, because the workflow cannot type one. The key is ECDSA P-384 because NIST deprecated Ed25519 in December 2026.

   ```powershell
   ssh-keygen -t ecdsa -b 384 -C "settle schemas" -f "$env:TEMP\settle-schemas"
   ```

5. Add the public half to the site's repository, with write access.

   ```powershell
   gh repo deploy-key add "$env:TEMP\settle-schemas.pub" --repo settle-tool/settle-tool.github.io --title "settle release workflow" --allow-write
   ```

6. Add the private half as a secret of the `schemas` environment, so that only the job that publishes the schemas can read it.

   ```powershell
   Get-Content -Raw "$env:TEMP\settle-schemas" | gh secret set SCHEMAS_DEPLOY_KEY --repo settle-tool/settle --env schemas
   ```

7. Delete both files. If the key is ever needed again, make a new one.

   ```powershell
   Remove-Item "$env:TEMP\settle-schemas", "$env:TEMP\settle-schemas.pub"
   ```
