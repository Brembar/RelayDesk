# Security and privacy

RelayDesk 4.0 is a Windows release candidate. Treat the local workspace, authorised tools and model outputs as separate trust boundaries.

## Reporting a problem

Use the repository's **Security → Report a vulnerability** option when available. If private reporting is unavailable, open a minimal issue requesting a private contact channel. Leave sensitive details out of public issues. Never include a real key, access token, session, private workspace, personal screenshot or live exploit.

Include the affected build, Windows version, provider type, relevant permissions, expected behaviour and a minimal reproduction using fictional data. If a key was exposed, revoke it with the issuing provider.

## Before running

- **Local data.** RelayDesk stores state under `%LOCALAPPDATA%\RelayDesk`. Provider key protection does not encrypt all conversations, project notes or logs. Keep backups private.
- **Providers.** Review the destination and outgoing content, including images, project context and earlier replies. A local endpoint can still be backed by an external service.
- **Desktop tools.** Use a test project and grant the minimum app and file access needed. Review each proposed action. Emergency stop cannot undo actions already delivered.
- **Builds.** Git hooks, build targets and tests can run code as your Windows user. Inspect untrusted repositories before opening them in a build pipeline.
- **Sharing.** Use a trusted team drive with atomic file creation. Review draft results before sharing them. Keep room passphrases and backup files out of Git.
- **Updates.** The source build and CI package are unsigned. Keep signing certificates outside the repository. Verify the publisher and public key independently before enabling a release channel.
