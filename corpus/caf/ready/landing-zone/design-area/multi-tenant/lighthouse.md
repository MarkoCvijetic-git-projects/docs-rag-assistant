---
title: "Azure Lighthouse usage in Azure landing zones multitenant scenarios"
description: "Learn how Azure Lighthouse is used in environments with multiple Microsoft Entra tenants with Azure landing zones."
source_url: https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/multi-tenant/lighthouse
source_commit: 2348ff3b394675f7b608efeb53f1eb741f2b9698
license: CC-BY-4.0
---

# Azure Lighthouse usage in Azure landing zones multitenant scenarios

[Azure Lighthouse](https://learn.microsoft.com/azure/lighthouse/overview) enables multitenant management with scalability, higher automation, and enhanced governance across resources. Azure Lighthouse can be adopted in Azure landing zone scenarios in single or multitenant architectures.

The following considerations and recommendations describe common scenarios for Azure Lighthouse in Azure landing zone deployments.

## Considerations

- Azure Lighthouse isn't supported across Azure clouds, such as Azure public cloud to Azure Government cloud. For more information, see [Cross-region and cloud considerations](https://learn.microsoft.com/azure/lighthouse/overview#cross-region-and-cloud-considerations).
- Azure Lighthouse supports delegations of subscriptions or resource groups, not management groups or tenants. For a solution to onboarding multiple subscriptions within a management group, see [Onboard all subscriptions in a management group](https://learn.microsoft.com/azure/lighthouse/how-to/onboard-management-group). This policy follows the Azure landing zones design principle of [policy-driven governance](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-principles#policy-driven-governance).
- For information about the limitations of role support with Azure Lighthouse, see [Role support for Azure Lighthouse](https://learn.microsoft.com/azure/lighthouse/concepts/tenants-users-roles#role-support-for-azure-lighthouse).

## Recommendations

- See [Azure Lighthouse in enterprise scenarios](https://learn.microsoft.com/azure/lighthouse/concepts/enterprise).
- If you're an ISV, see [Azure Lighthouse in ISV scenarios](https://learn.microsoft.com/azure/lighthouse/concepts/isv-scenarios).
- Use Azure Lighthouse in both directions between Microsoft Entra tenants to simplify management activities and reduce complex authentication and authorization scenarios. This action removes the reliance on Microsoft Entra B2B (Guest) accounts for user and workload identities, and it removes the need to have separate accounts for some activities.
- Use Microsoft Entra Privileged Identity Management (PIM) as part of your Azure Lighthouse delegations. For more information, see [Create eligible authorizations](https://learn.microsoft.com/azure/lighthouse/how-to/create-eligible-authorizations).
  - This feature requires Microsoft Entra ID P2 licensing but only from the source or managing Microsoft Entra tenant.

## Azure landing zones scenario - Azure Lighthouse and Private DNS at scale

The following diagram is an Azure landing zone scenario where Azure Lighthouse is used across multiple Microsoft Entra tenants to assist with Private Link and DNS integration.

When you use Azure Lighthouse, Azure Policy for Private Endpoints Private DNS Zone is automatically linked in **spoke** Microsoft Entra tenants to the centralized Private DNS Zones in the **hub** Microsoft Entra tenant. For more information, see [Private Link and DNS integration at scale](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-best-practices/private-link-and-dns-integration-at-scale).

[*[Image: Diagram of multiple Microsoft Entra tenants with Azure landing zones deployed using Azure Lighthouse in the Private DNS at scale scenario.]*](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/multi-tenant/media/lighthouse-dns.svg#lightbox)

When you use this architecture, workload landing zone owners have access to make changes to Private DNS Zone via Azure Lighthouse delegation authorizations. This access is useful if a different approach is used to manage the Private Endpoints DNS configuration, rather than Azure Policy. For more information, see [Private Link and DNS integration at scale](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-best-practices/private-link-and-dns-integration-at-scale).

## Next steps

> [Considerations and recommendations for multitenant Azure landing zone scenarios](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/multi-tenant/considerations-recommendations)
