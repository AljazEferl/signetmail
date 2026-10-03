# SignetMail license tool (issuer only)

Creates the issuer key pair and signs license keys. **Never** deploy this tool or the private key to a customer server.

## One-time setup

```bash
dotnet run --project tools/SignetMail.LicenseTool -- keygen --out ~/signetmail-license
```

- `license-private.key` — **secret**. Keep it in a password manager plus one offline copy. Never in git, never in chat, never on a server. If it is lost you can no longer issue licenses; if it leaks, anyone can mint licenses.
- `license-public.key` — public. Put its content into `LicenseKeys.IssuerPublicKey` (`src/SignetMail.Api/Licensing/LicenseService.cs`) and release a new image. Until you do, servers cannot verify keys (they show a notice on the License page) and run the built-in trial only.

## Issuing

```bash
# Paid: 100 active users until a date
dotnet run --project tools/SignetMail.LicenseTool -- issue --private ~/signetmail-license/license-private.key \
  --customer "Acme d.o.o." --kind paid --users 100 --until 2027-10-03 --out acme.lic

# Extended trial: 60 days, 25 users
dotnet run --project tools/SignetMail.LicenseTool -- issue --private ... --customer "Pilot Ltd" --kind trial --users 25 --days 60

# Your own installation: no expiry, no limit
dotnet run --project tools/SignetMail.LicenseTool -- issue --private ... --customer "Own use" --kind internal
```

Send the resulting text (starts with `SM1.`) to the customer, who pastes it under *Administration → License*.

## Checking a key

```bash
dotnet run --project tools/SignetMail.LicenseTool -- inspect --public ~/signetmail-license/license-public.key acme.lic
```

Keep a record of every issued key (the tool prints the license id, customer, users and expiry).

Without the .NET SDK: `docker run --rm -v "$PWD:/w" -w /w mcr.microsoft.com/dotnet/sdk:10.0 dotnet run --project tools/SignetMail.LicenseTool -- keygen --out /w/out`
