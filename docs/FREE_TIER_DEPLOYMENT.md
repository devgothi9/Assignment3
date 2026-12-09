# Free-tier deployment configuration

Approved direction: free-tier hosting and SQL. No paid upgrade or database overages are authorized.

## Prepared configuration

- Existing assignment web app: A1EventSignup20260929140015.
- Intended App Service tier: F1 (Free); 32-bit worker, Always On disabled.
- Region: Canada Central.
- Azure SQL: new General Purpose serverless database, free allowance enabled.
- On free SQL allowance exhaustion: AutoPause. Never change to BillOverUsage as a fallback.
- docs/free-tier-sql.json defines only a logical SQL server and a new free-tier database. It has no firewall rules, credentials, application settings, or Blob resources embedded.
- Supply its secure administratorPassword parameter privately at deployment. Establish approved firewall rules before connecting the app.
- Verify the deployed database actually reports useFreeLimit=true and freeLimitExhaustionBehavior=AutoPause before use.
- Do not remove useFreeLimit if Azure rejects eligibility.

## Subscription requirement

On November 11, 2026, Azure still reported the assignment's Azure for Students subscription as Disabled and its app as AdminDisabled. Free resource SKUs require an enabled subscription too. The deployment cannot be completed while this restriction remains.

The enabled AVD-Prod subscription has not been selected for this assignment.

## Banner storage

Blob Storage does not have an unconditional always-free storage SKU. It may be covered by available student credits or an eligible introductory storage allowance. Verify coverage before creating it under a strictly free-only request. Otherwise obtain approval for its small usage charges separately.

Do not reactivate or upgrade subscription billing automatically: existing paid resources can resume billing. Check all existing resource plans first.

## References

- SQL free-tier configuration: https://learn.microsoft.com/en-us/azure/azure-sql/database/free-tier
- App Service tier changes: https://learn.microsoft.com/en-us/azure/app-service/manage-scale-up
- Student subscription recovery: https://learn.microsoft.com/en-us/azure/cost-management-billing/manage/azurestudents-subscription-disabled

## Attempted F1 change

The assignment plan was verified to contain only A1EventSignup20260929140015. An authorized PATCH requesting the F1 Free SKU returned HTTP 409 with error code ReadOnlyDisabledSubscription. Azure reported that writes are prohibited until the subscription is re-enabled. The plan therefore remains S1; no downgrade or deployment is claimed.

The SQL template parsed successfully locally and its free-limit and AutoPause properties were checked. It has not been validated or deployed by Azure.
