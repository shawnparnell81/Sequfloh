# Connecting TORQD to NetSuite

For the NetSuite administrator. TORQD connects as a **server-to-server integration** using NetSuite's
**OAuth 2.0 Client Credentials (Machine to Machine)** flow. It does **not** use Token-Based Authentication (TBA): NetSuite
stops new TBA integrations in **2027.1** and plans to end TBA support in **2028.2**.

Start in the **Sandbox** account. The M2M mapping is per account and is cleared when a sandbox is refreshed, so repeat
steps 4-5 in Production when you are ready.

## What TORQD does in NetSuite

| Direction | Records | How |
|---|---|---|
| Reads | Items, vendors, customers, return authorizations | SuiteQL (`POST /services/rest/query/v1/suiteql`, `Prefer: transient`), incremental on `lastmodifieddate`, pages of 1,000 |
| Writes (off until enabled) | Inventory adjustments for MRB **scrap** dispositions | REST record API, **upsert by external ID** (`PUT /record/v1/inventoryAdjustment/eid:TORQD-MRB-...`), so a retry never creates a duplicate |

TORQD never deletes NetSuite records, never changes items, vendors or customers, and never posts holds, transfers or
shipping transactions. Inventory, warehouse, shipping and receiving stay in NetSuite.

## 1. Enable features

Setup > Company > Enable Features > **SuiteCloud**:
- Manage Authentication: **OAuth 2.0** ✔
- SuiteTalk (Web Services): **REST Web Services** ✔

## 2. Create a role for the integration (least privilege)

Setup > Users/Roles > Manage Roles > New: **TORQD Integration**

| Subtab | Permission | Level |
|---|---|---|
| Setup | Log in using OAuth 2.0 Access Tokens | Full |
| Setup | REST Web Services | Full |
| Lists | Items | View |
| Lists | Vendors | View |
| Lists | Customers | View |
| Lists | Subsidiaries | View |
| Transactions | Return Authorization | View |
| Transactions | Adjust Inventory | Create *(only if write-back will be used)* |
| Reports | SuiteAnalytics Workbook | View *(needed by SuiteQL on some accounts)* |

OneWorld: give the role access to the subsidiaries TORQD should read.

Create (or pick) an employee record for the integration and give it this role. Do not use an Administrator role.

## 3. Create the integration record

Setup > Integration > Manage Integrations > New
- Name: **TORQD QMS**  · State: **Enabled**
- Token-Based Authentication: **unchecked**
- OAuth 2.0: **Client Credentials (Machine to Machine) Grant** ✔ · Authorization Code Grant: unchecked
- Scope: **REST Web Services** ✔ (RESTlets and SuiteAnalytics Connect: unchecked)
- Save, then copy the **Client ID** (the client secret is not used by M2M).

## 4. Make the certificate

NetSuite accepts RSA-PSS keys of **3072 or 4096 bits** (signed PS256) or EC keys of 256/384/521 bits. Maximum validity is
**two years**. On any computer with OpenSSL:

```bash
openssl req -new -x509 -newkey rsa:4096 -keyout torqd-netsuite-private.pem \
  -sigopt rsa_padding_mode:pss -sha256 -sigopt rsa_pss_saltlen:64 \
  -out torqd-netsuite-public.pem -nodes -days 730 -subj "/CN=TORQD QMS/O=<company>"
```

- `torqd-netsuite-public.pem` is uploaded to NetSuite (next step).
- `torqd-netsuite-private.pem` goes **only** into Render as a secret (step 6). Do not email it or store it anywhere else.

## 5. Map the certificate

Setup > Integration > Manage Authentication > **OAuth 2.0 Client Credentials (M2M) Setup** > Create New
- Entity: the integration employee · Role: **TORQD Integration** · Application: **TORQD QMS**
- Certificate: upload `torqd-netsuite-public.pem` · Save
- Copy the **Certificate ID** shown in the list.

NetSuite emails Administrators two months, one month and 14 days before the certificate expires. Make a new one and map it
before then (up to five active certificates are allowed per integration, entity and role, so the new one can overlap the old).

## 6. Put the values in Render (TORQD service > Environment)

| Key | Value |
|---|---|
| `NetSuite__AccountId` | Account ID, e.g. `1234567_SB1` for sandbox 1, `1234567` for production |
| `NetSuite__ClientId` | Client ID from step 3 |
| `NetSuite__CertificateId` | Certificate ID from step 5 |
| `NetSuite__PrivateKeyPem` | The whole contents of `torqd-netsuite-private.pem` (one line with `\n` is fine) |
| `NetSuite__Scope` | `rest_webservices` (default) |
| `NetSuite__SyncEnabled` | `true` to pull on a schedule (default off) |
| `NetSuite__SyncMinutes` | Minutes between pulls (default 30, minimum 5) |
| `NetSuite__WriteBackEnabled` | `true` to send MRB scrap adjustments (default **off**) |
| `NetSuite__ScrapAccountId` | Internal ID of the scrap / inventory adjustment GL account (write-back only) |
| `NetSuite__LocationId` | Internal ID of the location adjustments come from (write-back only) |
| `NetSuite__SubsidiaryId` | OneWorld only: subsidiary internal ID for adjustments |

Save; Render restarts the service.

## 7. Test

In TORQD: Admin > **NetSuite** > **Test connection**. It signs in and reads one subsidiary. Then **Pull now** reads
items, vendors, customers and return authorizations and shows counts in the sync log. Nothing is written to NetSuite until
`NetSuite__WriteBackEnabled` is `true` and someone queues an MRB scrap disposition.

## Governance and safety

- One access token (valid 60 minutes) is reused for every call and renewed a few minutes early.
- HTTP 429 (`CONCURRENCY_LIMIT_EXCEEDED`) and 5xx are retried with exponential backoff and jitter, honouring `Retry-After`.
- SuiteQL respects the 1,000 row page and 100,000 row limits; user input is only sent as bound parameters.
- `X-NetSuite-PropertyNameValidation: error` is sent on writes so a wrong field name fails instead of being ignored.
- Write-backs carry an external ID (`TORQD-MRB-<id>`) and use upsert, so a retry updates the same NetSuite record.
- Secrets live only in Render's environment. TORQD never stores or displays them; Admin > NetSuite shows only which are set.
- Every test, sync and write-back is in TORQD's audit trail and sync log.

## Common errors

| TORQD says | Usual cause |
|---|---|
| invalid_client | Wrong Client ID or Certificate ID, or the certificate isn't mapped to this integration + entity + role |
| invalid_grant | Certificate expired or revoked, or the server clock is off |
| unauthorized_client | The integration record doesn't have Client Credentials (M2M) Grant ticked |
| 401 on queries | The role lacks *Log in using OAuth 2.0 Access Tokens* or *REST Web Services* |
| 403 on a record | The role lacks permission for that record type |
| Works in sandbox, fails in production | The M2M mapping and certificate were only set up in sandbox |
