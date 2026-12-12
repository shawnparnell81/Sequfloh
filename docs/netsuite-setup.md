# Connecting TORQD to NetSuite

For the NetSuite administrator. Enter the values in TORQ'D at Admin > NetSuite. Sandbox and production are stored separately. The connection you are editing and the active connection are different controls. Saving one does not change which is active. Nothing calls NetSuite until Enabled is ticked and saved.

Inventory, warehouse, shipping and receiving stay in NetSuite.

TORQ'D can sign in in either of these ways. Oracle's current guidance is to use OAuth 2.0 for a new integration. Starting in NetSuite 2027.1, new token-based authentication integrations cannot be created for REST web services, SOAP, or RESTlets. Support for ones that already exist is planned to end, tentatively in 2028.2.

## OAuth 2.0 machine-to-machine

1. Setup > Company > Enable Features. On the SuiteCloud subtab, under Manage Authentication, tick OAuth 2.0. Tick Client SuiteScript and Server SuiteScript on that subtab only if a RESTlet will be called.
2. Setup > Company > Setup Tasks > Enable Features. On the SuiteCloud subtab, under SuiteTalk (Web Services), tick REST Web Services. On the Analytics subtab, tick SuiteAnalytics Workbook.
3. Setup > Users/Roles > Manage Roles. On the role's Permissions subtab, Setup subtab, add Log in using OAuth 2.0 Access Tokens (Full) and REST Web Services (Full). On the Reports subtab, add SuiteAnalytics Workbook (Edit). On the Lists subtab, add Subsidiaries (View). Do not use the Administrator role for the integration user.
4. Setup > Integration > Manage Integrations > New. State: Enabled. On the Authentication subtab, tick Client Credentials (Machine to Machine) Grant, and tick REST Web Services. Tick RESTlets only if TORQ'D's RESTlet scope is ticked. Leave Token-based Authentication unticked. Save and copy the Client ID. It is shown only once. This sign-in does not send the client secret.
5. The mapping is created by an Administrator, or by a role with OAuth 2.0 Authorized Applications Management (that permission requires two-factor authentication). Setup > Integration > Manage Authentication > OAuth 2.0 Client Credentials (M2M) Setup > Create New. Choose the entity, the role, and this application, and upload the public certificate. Five active certificates are allowed for each integration, entity, and role. A revoked or expired certificate needs a new mapping. Copy the Certificate ID into TORQ'D.
6. TORQ'D can generate the certificate. The default is EC P-256 (ES256). RSA 3072 and 4096 are offered as RSA-PSS. .NET's PSS salt length is the SHA-256 hash length (32 bytes). Oracle's OpenSSL sample uses salt length 64, which TORQ'D cannot set. If NetSuite rejects a TORQ'D RSA certificate, use the OpenSSL commands below.
7. The mapping is not copied from production to sandbox, and a sandbox refresh clears it. Set it up in each account.

## OpenSSL certificate commands

These are Oracle's samples from Certificate Conditions.

EC P-256:

```bash
openssl req -new -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -pkeyopt ec_param_enc:named_curve -nodes -days 365 -out public.pem -keyout private.pem
```

EC P-521:

```bash
openssl req -new -x509 -newkey ec -pkeyopt ec_paramgen_curve:secp521r1 -pkeyopt ec_param_enc:named_curve -nodes -days 365 -out public.pem -keyout private.pem
```

RSA-PSS (salt length 64):

```bash
openssl req -new -x509 -newkey rsa:4096 -keyout private.pem -sigopt rsa_padding_mode:pss -sha256 -sigopt rsa_pss_saltlen:64 -out public.pem -nodes -days 365
```

Upload `public.pem`. Paste `private.pem` into TORQ'D.

The private key stays in TORQ'D, encrypted. It is not shown again.

## Token-based authentication

Only for an integration that already exists.

1. Setup > Company > Enable Features. On the SuiteCloud tab, under Manage Authentication, tick Token-based Authentication.
2. Setup > Integration > Manage Integrations > New. On the Authentication tab, tick Token-based Authentication. Save and copy the consumer key and consumer secret. They are shown only once.
3. Setup > Users/Roles > Access Tokens > New. Choose the application, user, and role. Copy the token ID and token secret. They are shown only once.
4. Setup > Users/Roles > User Management > Manage Roles. Setup subtab: REST Web Services (Full) and Log in using Access Tokens (Full). Reports subtab: SuiteAnalytics Workbook (Edit). Lists subtab: Subsidiaries (View).

The realm is the account ID in capitals with an underscore, for example 1234567_SB1. The host uses a hyphen and lowercase, for example 1234567-sb1.

## Account ID

The account ID is at the start of the NetSuite URL, and on Setup > Company > Company Information. Sandbox and Release Preview ids contain an underscore. In the host, that underscore becomes a hyphen and the letters become lowercase.

## RESTlet

Optional. Script and deploy are the numbers in `https://<accountid>.restlets.api.netsuite.com/app/site/hosting/restlet.nl?script=6&deploy=1`. TORQ'D stores them and does not call the RESTlet.

## Test

Admin > NetSuite > Test connection, after Enabled is ticked and saved. Sign-in is reported on its own. Then one SuiteQL read runs (`SELECT id FROM subsidiary`). A 400 or a 403 after sign-in is shown as a permission problem. While Enabled is off, TORQ'D does not call NetSuite. Pulls of items, vendors, customers, and return authorizations, and the MRB scrap write-back, use the same gate. Write-back still needs `NetSuite__WriteBackEnabled`, `NetSuite__ScrapAccountId`, and `NetSuite__LocationId` on the server. If the saved profile has no credentials, TORQ'D falls back to `NetSuite__AccountId`, `NetSuite__ClientId`, `NetSuite__CertificateId`, and `NetSuite__PrivateKeyPem`.
