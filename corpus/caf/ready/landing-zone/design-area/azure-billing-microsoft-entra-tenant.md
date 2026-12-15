---
title: "Azure billing offers and Microsoft Entra tenants"
description: "Understand Azure billing offers and Microsoft Entra tenants."
source_url: https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/azure-billing-microsoft-entra-tenant
source_commit: 2348ff3b394675f7b608efeb53f1eb741f2b9698
license: CC-BY-4.0
---

# Azure billing offers and Microsoft Entra tenants

This critical design area focuses on the two highest levels of alignment across all of your Azure deployments; your Azure billing offer and the association of that offer with a Microsoft Entra tenant.

## Design area review

**Scope:** The objective of this exercise is to evaluate the various [offer types](https://azure.microsoft.com/support/legal/offer-details/) and Microsoft Entra tenant association is best suited for your overall environment.

**Out of scope:** This design area doesn't focus on the identity or management aspects of Microsoft Entra ID, only the tenant in which your identities will ultimately be hosted. That guidance will be reviewed in the [identity and access management design area](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/identity-access).

## Design area overview

The Azure service presents a range of [active subscription offers](https://azure.microsoft.com/support/legal/offer-details/), and customers can use these offers at the same time to gain flexible billing options. Example subscriptions include Enterprise Agreement (Enterprise Agreement), Microsoft customer agreement, cloud service provider, and others.

*[Image: Diagram that shows Azure scopes within one Microsoft Entra tenant with various billing offers and subscriptions.]*

The Azure landing zone architecture supports subscriptions from any [Azure offer](https://azure.microsoft.com/support/legal/offer-details/). Subscriptions can only exist within one Microsoft Entra tenant to then relocate into the management group hierarchy within that tenant. They can then be managed by the various controls with enterprise-scale platforms like Azure Policy and role-based access control (RBAC).

> **Note:**
> The Azure landing zone reference architecture implementation is scoped and deployed to one Microsoft Entra tenant; however, billing options can span across multiple Microsoft Entra tenants. For example, an Enterprise Agreement enrollment supports Azure subscriptions across different Microsoft Entra tenants.

Explore the further information, considerations and recommendations for each approach below:

- [Enterprise Agreement (EA)](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/azure-billing-enterprise-agreement)
- [Microsoft customer agreement (MCA)](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/azure-billing-microsoft-customer-agreement)
- [Cloud solution provider agreement (CSP)](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/azure-billing-cloud-solution-provider)
- [Define a Microsoft Entra tenant](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/azure-ad-define)
