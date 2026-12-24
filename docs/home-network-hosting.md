# Home-network test hosting

This deployment runs a separate **test database**, not the live `taherishop.com` database. It does not synchronize registrations or financial entries with the live site. The React panel displays a test-environment banner in this image only.

## Installed host

- Ubuntu host: `mehdi-lab`, current LAN `192.168.0.0/24`.
- Panel: `https://mehdi-lab.local:7443/panel/`; current fallback `https://192.168.0.222:7443/panel/`.
- Windows users install the supplied public CA certificate in their own Trusted Root store before connecting. The distributable ZIP contains only the public certificate, installer, fingerprint and Persian RTL guide. Credentials are delivered separately.
- Docker is enabled at boot; Wi-Fi is a system connection with autoconnect and a system-stored secret. No desktop session or Codex process is required.
- Sleep, suspend and hibernation targets have been masked by the owner. Normal shutdown remains available. Undo, if intentionally needed: `sudo systemctl unmask sleep.target suspend.target hibernate.target hybrid-sleep.target`.
- Router DHCP reservation is recommended for the host if clients cannot resolve mDNS. No router port forwarding is required or configured. Never expose this test deployment to the Internet.

## Files and storage

Run Compose from the repository root with its **private environment file outside Git**:

```bash
docker compose --env-file ../.home-hosting/compose.env -f deploy/home/compose.yaml ps
docker compose --env-file ../.home-hosting/compose.env -f deploy/home/compose.yaml up -d
```

All three services use `restart: unless-stopped`; Docker is enabled at boot. An intentionally stopped container stays stopped until explicitly started. See [Docker restart policies](https://docs.docker.com/engine/containers/start-containers-automatically/).

Named volumes on the host's internal disk retain SQL data, uploaded images, Data Protection keys, the mounted HTTPS certificate, and backups. The project directory on Hard2 is not a runtime bind mount. Do **not** use `down -v`, delete these volumes, or run volume pruning against them.

The SQL service has no published host port. The web service runs as a non-root user with a read-only root filesystem and a restricted database login. The backup service uses a separate `db_backupoperator` login. HTTPS certificate private keys are mounted rather than baked into images. Application LAN filtering uses the actual remote address, never a caller-supplied forwarding header. Public deployments leave `HomeHosting:AllowedNetworks` unset.

The installed setup uses a SQL Server Developer image for non-production testing only. A future live deployment needs an appropriately licensed edition and a separate production deployment review.

## Backups and recovery

The backup service immediately backs up `TaheriHomeTest` and then repeats every six hours, retrying failures after one minute. SQL backups use `COPY_ONLY` and `CHECKSUM`. Each successful backup has a matching `*-state.tar.gz` archive containing uploaded images, Data Protection keys and the server PFX. These archives contain secrets and must be kept private. The CA private key and deployment credentials remain in the private `.home-hosting` directory and need a separate protected copy.

```bash
docker logs --tail 20 taherishop-home-backup
```

Backups are retained without automatic deletion; monitor free disk space. Export regular protected copies to another physical disk. The backup volume alone does not protect against failure of the host disk. The SQL backup and filesystem archive are taken sequentially; pause entry/uploads for a coordinated recovery point before a critical upgrade. Do not copy raw live MDF/LDF files as a replacement for SQL backup.

For recovery, first preserve the current volumes, private configuration, and available backup pairs. Verify the selected SQL backup with `RESTORE VERIFYONLY ... WITH CHECKSUM`, then restore to a **new database** using `MOVE` for its logical files. Restore its matching state archive into new state/certificate volumes with ownership for application UID 1654. Restore the private environment and certificate password securely, point a separate Compose project at the restored database/volumes, and verify login, balances, documents and uploaded images before switching. Never overwrite the original database as a first recovery step. Installation-time cloning scripts must not be rerun over an environment containing new entries.

## Updating

Review and merge the feature PR first. Back up before upgrades, build the React panel and publish the .NET application into ignored `deploy/home/publish/`, excluding local overrides and `App_Data`. Then build a new immutable image tag:

```bash
docker build -t taherishop-home:RELEASE -f deploy/home/Dockerfile deploy/home
```

Update only `TAHERI_RELEASE` in the private environment file, review any schema migration requirements, and run Compose `up -d web`. Keep the prior image for rollback; schema changes may require a coordinated database recovery. Do not restore the initial demo database during upgrades. The backup image is built from `deploy/home/Dockerfile.backup` with the same build context.

The host-specific CPU range `0-15`, memory limits, bridge subnet, allowed LAN ranges, certificate SANs and public base URL must be reviewed before moving this configuration to another host/network. Volume ownership must allow SQL UID 10001 and web/backup UID 1654; the backup directory uses group 1654 and setgid so both can write.

## Certificates and verification

The installed server certificate is valid for one year; renew it before expiry using the preserved private CA, keep the same required hostname/IP SANs, replace the PFX in the certificate volume, then recreate the web container. No automatic certificate renewal is configured. Never share the CA private key, server PFX or private environment file with Windows users.

Verification for this deployment includes the .NET suite, TLS validation with the private CA, secure antiforgery/captcha endpoints using the restricted application login, administrator credential/role checks, checksum backup verification, and service recovery after process termination and database restart. A physical power failure and connection from the actual Windows laptop must still be checked in the owner's environment; container recovery tests do not simulate a full power outage.
