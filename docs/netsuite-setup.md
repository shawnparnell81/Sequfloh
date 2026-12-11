# Connecting TORQD to NetSuite

For the NetSuite administrator. Enter the values in TORQ'D at Admin > NetSuite. Sandbox and production are stored separately. The active one is the radio button on that page. Nothing is read or written on a schedule.

Inventory, warehouse, shipping and receiving stay in NetSuite.

TORQ'D can sign in in either of these ways. Oracle's current guidance is to use OAuth 2.0 for a new integration. Starting in NetSuite 2027.1, new token-based authentication integrations cannot be created for REST web services, SOAP, or RESTlets. Support for ones that already exist is planned to end, tentatively in 2028.2.

## OAuth 2.0 machine-to-machine

1. Setup > Company > Enable Features. On the SuiteCloud subtab, under Manage Authentication, tick OAuth 2.0. Tick Client SuiteScript and Server SuiteScript on that subtab only if a RESTlet will be called.
2. Setup > Company > Setup Tasks > Enable Features. On the SuiteCloud subtab, under SuiteTalk (Web Services), tick REST Web Services. On the Analytics subtab, tick SuiteAnalytics Workbook.
3. Setup > Users/Roles > Manage Roles. On the role's Permissions subtab, Setup subtab, add Log in using OAuth 2.0 Access Tokens (Full) and REST Web Services (Full). On the Reports subtab, add SuiteAnalytics Workbook (Edit). Do not use the Administrator role.
4. Setup > Integration > Manage Integrations > New. State: Enabled. On the Authentication subtab, tick Client Credentials (Machine to Machine) Grant, and tick REST Web Services. Tick RESTlets only if TORQ'D's RESTlet scope is ticked. Leave Token-based Authentication unticked. Save and copy the Client ID. It is shown only once. This sign-in does not send the client secret.
5. In TORQ'D, generate a certificate (or bring a public x.509 certificate: RSA 3072 or 4096 bits, or EC 256, 384, or 521 bits, valid for at most two years). Upload the public file at Setup > Integration > Manage Authentication > OAuth 2.0 Client Credentials (M2M) Setup > Create New. Choose the entity, the role, and this application. Copy the Certificate ID into TORQ'D.
6. The mapping is not copied from production to sandbox, and a sandbox refresh clears it. Set it up in each account.

The private key stays in TORQ'D, encrypted. It is not shown again.

## Token-based authentication

Only for an integration that already exists.

1. Setup > Company > Enable Features. On the SuiteCloud tab, under Manage Authentication, tick Token-based Authentication.
2. Setup > Integration > Manage Integrations > New. On the Authentication tab, tick Token-based Authentication. Save and copy the consumer key and consumer secret. They are shown only once.
3. Setup > Users/Roles > Access Tokens > New. Choose the application, user, and role. Copy the token ID and token secret. They are shown only once.
4. Setup > Users/Roles > User Management > Manage Roles. Setup subtab: REST Web Services (Full) and Log in using Access Tokens (Full). Reports subtab: SuiteAnalytics Workbook (Edit).

The realm is the account ID in capitals with an underscore, for example 1234567_SB1. The host uses a hyphen and lowercase, for example 1234567-sb1.

## Account ID

The account ID is at the start of the NetSuite URL, and on Setup > Company > Company Information. Sandbox and Release Preview ids contain an underscore. In the host, that underscore becomes a hyphen and the letters become lowercase.

## RESTlet

Optional. Script and deploy are the numbers in `https://<accountid>.restlets.api.netsuite.com/app/site/hosting/restlet.nl?script=6&deploy=1`. TORQ'D stores them and does not call the RESTlet.

## Test

Admin > NetSuite > Test connection. Sign-in is reported on its own. Then one SuiteQL read runs. If sign-in works and the role cannot run the read, both results are shown.
