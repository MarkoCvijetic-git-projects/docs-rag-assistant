---
title: "Organize your Azure resources effectively"
description: "Learn how to structure Azure resources using management hierarchies, naming conventions, and tags to streamline operations and cost management."
source_url: https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-setup-guide/organize-resources
source_commit: 2348ff3b394675f7b608efeb53f1eb741f2b9698
license: CC-BY-4.0
---

# Organize your Azure resources effectively

This article explains how to organize Azure resources for optimal security, management, and cost tracking. Proper resource organization enables consistent governance, simplified operations, and clear cost attribution across your workloads.

**Prerequisite:** [Create an Azure account](https://azure.microsoft.com/pricing/purchase-options/azure-account?cid=msft_learn). **Startups** see if you qualify for [Azure credits](https://www.microsoft.com/startups).

## Establish a consistent naming convention

A naming convention provides standardized identification across Azure resources, billing statements, and automation scripts. Consistent resource naming reduces management overhead and prevents resource conflicts across teams. Here's how to define a naming convention.

1. **Understand name permanence.** Azure resource names cannot be changed after creation. Include only information that remains constant in the name. Use tags to capture other details.

1. **Follow Azure naming rules.** There are [naming rules for every Azure resource](https://learn.microsoft.com/azure/azure-resource-manager/management/resource-name-rules). Azure names must follow three general principles:

    - Names need to be unique within the scope of the Azure resource (varies between resource).
    - Names need to meet length requirements (varies between resources).
    - Names can only contain valid characters (varies between resources).

1. **Use abbreviations.** Use [Azure resource abbreviations](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-best-practices/resource-abbreviations) to keep resource names within length limits.

1. **Define a naming convention.** You need a standardized way to name Azure resources. Tailor the naming convention to your specific needs. such as `{Azure resource abbreviation}{workload name, parent resource, or purpose}{environment}{region}{instance}`. Not every resource name needs to include the same information. For example, management groups and subscriptions often contain department information while workload resources don't. Use a hyphen `-` between naming components to make the name more readable, but, note, not all Azure resources allow you to use a hyphen. For more information and examples, see [Define your naming convention](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-best-practices/resource-naming).

## Apply resource tags

Resource tags provide name-value metadata for resource identification, cost allocation, and tracking. Tags supplement your naming convention with flexible categorization that supports business processes and automation workflows. Use tags to capture relevant information such as resource type, application name, environment, department, and location. See [steps to apply tags](https://learn.microsoft.com/azure/azure-resource-manager/management/tag-resources-portal).

| Name           | Value               |
|---------------|---------------------|
| Azure resource | `resource: storage account` `resource: sql database` |
| Application name | `app : training` `app : webapp` |
| Environment    | `env : dev` `env : prod` |
| Department     | `dept : finance` `dept : sales` |
| Location       | `region : eastus` `region : westus` |

For a mature tagging approach, see [Define your tagging strategy](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-best-practices/resource-tagging).

## Build a management hierarchy

A management hierarchy defines governance boundaries for Azure resources. Azure provides four management levels where governance policies, role-based access controls, and budgets flow from higher levels to lower levels. Structure your hierarchy to align with your requirements.

1. **Create management groups for distinct workload types.** Establish [management groups](https://learn.microsoft.com/azure/governance/management-groups/create-management-group-portal) for distinct workload types. At a minimum, create management groups to separate internal (corporate) workloads from internet-facing (online) workloads. Use functional names for your management groups such as "Workloads," "Platform," "Online," and "Corporate." Each management group inherits settings from the [root management group](https://learn.microsoft.com/azure/governance/management-groups/overview#root-management-group-for-each-directory).

1. **Create subscriptions to separate workload environments.** Create separate Azure subscriptions for development, testing, and production environments to ensure isolation and cost tracking. This strategy prevents cross-environment dependencies and enables environment-specific policies. See [steps to create Azure subscriptions](https://learn.microsoft.com/azure/cost-management-billing/manage/create-subscription) and [programmatic subscription creation](https://learn.microsoft.com/azure/cost-management-billing/manage/programmatically-create-subscription).

1. **Use resources groups to group resources by lifecycle.** Place resources with shared lifecycles into the same [resource group](https://learn.microsoft.com/azure/azure-resource-manager/management/manage-resource-groups-portal#create-resource-groups). This approach streamlines deployment, updates, and deletions. Use infrastructure-as-code templates for consistent deployment. See [steps to deploy resources](https://learn.microsoft.com/azure/azure-resource-manager/management/manage-resources-portal#deploy-resources-to-a-resource-group).

1. **Align resource locations with the resource group.** Place resources in the same region as their resource group to optimize performance and simplify management. For details, see [Resource group location alignment](https://learn.microsoft.com/azure/azure-resource-manager/management/overview#resource-group-location-alignment). If resources span multiple regions, move them to a [new resource group or subscription](https://learn.microsoft.com/azure/azure-resource-manager/management/move-resource-group-and-subscription).

For a more mature resource hierarchy, see [Azure landing zone resource organization](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-best-practices/resource-tagging).

## Next step

> [Set up governance](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-setup-guide/governance-compliance)
