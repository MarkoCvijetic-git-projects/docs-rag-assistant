---
title: "Azure Enterprise Agreement enrollment design area guidance"
description: "Understand the Enterprise Agreement enrollments and Microsoft Entra tenants design area."
source_url: https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/azure-billing-enterprise-agreement
source_commit: 2348ff3b394675f7b608efeb53f1eb741f2b9698
license: CC-BY-4.0
---

# Plan for Enterprise Agreement enrollment

Enterprise Agreement enrollment represents the commercial relationship between Microsoft and how your organization uses Azure. It provides billing foundation for your subscriptions and how your digital estate is administered. The Microsoft Cost Management blade in the Azure portal helps you to manage your Enterprise Agreement enrollment. An enrollment often represents an organization's hierarchy, including departments, accounts, and subscriptions. This hierarchy represents cost centers within an organization.

> **Note:**
> The Azure EA portal [https://ea.azure.com](https://ea.azure.com) has been retired as of February 15, 2024. Customers should now use the Cost Management blade in the Azure portal to manage their enrollments as documented further in:
>
> - [Azure EA portal administration](https://learn.microsoft.com/azure/cost-management-billing/manage/ea-portal-administration)
> - [Get started with your Enterprise Agreement billing account](https://learn.microsoft.com/azure/cost-management-billing/manage/ea-direct-portal-get-started)

*[Image: Diagram that shows Azure Enterprise Agreement hierarchies.]*

- Departments help to segment costs into logical groupings and set a budget or quota at the department level. The quota isn't firmly enforced; it's used for reporting purposes.

- Accounts are organizational units in the Cost Management blade of the Azure portal. They can be used to manage subscriptions and access reports.

- Subscriptions are the smallest units in the Azure portal. They're containers for Azure services that are managed by a Service Administrator. This is where your organization deploys Azure services.

- [Enterprise Agreement enrollment roles](https://learn.microsoft.com/azure/cost-management-billing/manage/understand-ea-roles#enterprise-user-roles) link users with their functional role. These roles are:

  - Enterprise Administrator
  - Department Administrator
  - Account owner
  - Service Administrator
  - Notification Contact

## How an Enterprise Agreement enrollment relates to Microsoft Entra ID and Azure RBAC

When your organization uses an Enterprise Agreement enrollment for Azure subscriptions, it's important to understand the various authentication and authorization boundaries and the relationship between these boundaries.

There is an inherent trust relationship between Azure subscriptions and a Microsoft Entra tenant, which is described further in [Associate or add an Azure subscription to your Microsoft Entra tenant](https://learn.microsoft.com/entra/fundamentals/how-subscriptions-associated-directory). An Enterprise Agreement enrollment can also use a Microsoft Entra tenant as an identity provider, depending on the [authentication level](https://learn.microsoft.com/azure/cost-management-billing/manage/ea-portal-troubleshoot#authentication-level-types) set on the enrollment and which option was selected when the enrollment account owner was created. However, apart from the account owner, Enterprise Agreement enrollment roles don't provide access to Microsoft Entra ID or the Azure subscriptions within that enrollment.

For example, a finance user is granted an Enterprise Administrator role on the Enterprise Agreement enrollment. They're a standard user without elevated permissions or roles assigned to them in Microsoft Entra ID or on any Azure management group, subscription, resource group, or resource. The finance user can only perform the roles listed at [Managing Azure Enterprise Agreement roles](https://learn.microsoft.com/azure/cost-management-billing/manage/understand-ea-roles#enterprise-administrator) and can't access the Azure subscriptions on the enrollment. The only Enterprise Agreement role with access to Azure subscriptions is the account owner because this permission was granted when the subscription was created.

*[Image: Diagram that shows Azure Enterprise Agreement relationship with Microsoft Entra ID and RBAC.]*

## Design considerations

- Review the guidance on [Subscription vending](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/subscription-vending) to plan from the start of your Azure landing zone journey how to automate subscription creation and management as a self-service function within your organization.

- The enrollment provides a hierarchical organizational structure to govern how subscriptions are managed. For more information, see [Managing Azure Enterprise Agreement roles](https://learn.microsoft.com/azure/cost-management-billing/manage/understand-ea-roles#azure-enterprise-portal-hierarchy).

- A range of administrators can be assigned to a single enrollment.

- Each subscription should have a designated account owner. See [Azure EA administration guide](https://learn.microsoft.com/azure/cost-management-billing/manage/ea-portal-administration#change-azure-subscription-or-account-ownership) for details on how to change this, if needed.

- Each account owner is a subscription owner for any subscriptions provisioned under that account.

- A subscription can belong to only one account at a time.

- A specific set of criteria can be used to determine whether a subscription should be suspended.

- Departments and accounts can filter enrollment billing and usage reports.

- Review [Programmatically create Azure Enterprise Agreement subscriptions with the latest APIs](https://learn.microsoft.com/azure/cost-management-billing/manage/programmatically-create-subscription-enterprise-agreement?tabs=rest#limitations-of-azure-enterprise-subscription-creation-api) for more information about Enterprise Agreement subscription limitations.

> **Warning:**
> You will not be able to create new subscriptions or transfer existing subscriptions from an enrollment account if the associated UPN is deleted from Microsoft Entra ID.
## Design recommendations

- Implement a [Subscription vending](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/subscription-vending) strategy to automate subscription creation and management as a self-service function within your organization.

- Only use the authentication type `Work or school account` for all account types. Avoid using the `Microsoft account (MSA)` account type.

- Set up a Notification Contact email address to ensure notifications are sent to an appropriate group mailbox.

- An organization can have various structures, including functional, divisional, geographic, matrix, or team structures. Using departments and accounts to map your organization's structure to your enrollment hierarchy can help with separating billing.

- Use [Cost Management](https://learn.microsoft.com/azure/cost-management-billing/cost-management-billing-overview) reports and views, which can use Azure metadata (for example, tags and location) to explore and analyze your organization's costs.

- Restrict and minimize the number of account owners within the enrollment to limit administrator access to subscriptions and associated Azure resources.

- Assign a budget for each department and account, and establish an alert associated with the budget.

- Create new departments for IT only if the corresponding business domains have independent IT capabilities.

- If you use multiple Microsoft Entra tenants, verify that the account owner is associated with the same tenant as where subscriptions for the account are provisioned.

- For development/testing (dev/test) workloads, use the [Enterprise Dev/Test](https://learn.microsoft.com/azure/cost-management-billing/manage/ea-portal-administration#enterprise-devtest-offer) offer, where available. Ensure you comply with the [terms of use](https://azure.microsoft.com/offers/ms-azr-0148p/).

- Don't ignore notification emails sent to the notification account email address. Microsoft sends important Enterprise Agreement prompts to this account.

- Don't move, rename or delete the Entra ID user associated to EA enrollment account.

- Periodically audit the Cost Management blade in the Azure portal to review who has access, and when possible, avoid using a Microsoft account.

- [Enable both **DA View Charges** and **AO View Charges** on every Enterprise Agreement enrollment](https://learn.microsoft.com/azure/cost-management-billing/costs/assign-access-acm-data#enable-access-to-costs-in-the-azure-portal) to allow users with the correct permissions to view Cost Management data.

- Any user that has permissions upon an enrollment to create subscriptions, as detailed [here](https://learn.microsoft.com/azure/cost-management-billing/manage/understand-ea-roles#enterprise-user-roles), must be protected with multifactor authentication as any other privileged account should be as documented [here](https://learn.microsoft.com/entra/identity/role-based-access-control/security-planning?bc=%2Fazure%2Fcloud-adoption-framework%2F_bread%2Ftoc.json&toc=%2Fazure%2Fcloud-adoption-framework%2Ftoc.json)
