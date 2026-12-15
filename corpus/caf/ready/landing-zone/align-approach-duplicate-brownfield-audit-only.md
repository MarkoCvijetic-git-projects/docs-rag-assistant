---
title: "Scenario- Transition an environment by duplicating a landing zone management group"
description: "Learn about an approach to transition to the Azure landing zone reference architecture by duplicating a landing zone management group."
source_url: https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/align-approach-duplicate-brownfield-audit-only
source_commit: 2348ff3b394675f7b608efeb53f1eb741f2b9698
license: CC-BY-4.0
---

# Scenario: Transition an environment by duplicating a landing zone management group

This article describes an example approach that transitions an environment to the Azure landing zone reference architecture by duplicating the landing zone management group with policies in *audit only* mode. With this approach, you can quickly access the new desired target architecture and then assess the application or workload subscriptions for compliance. This approach eliminates the risk of affecting the workload teams because the policies are in *audit only* mode.

## Transition to the Azure landing zone reference architecture

Prior to implementing this approach, review [Azure landing zone reference architecture](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/), [Azure landing zone design principles](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-principles), and [Azure landing zone design areas](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-areas).

Use this approach to transition to the Azure landing zone reference architecture:

1. Deploy the [Azure landing zone](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/#deploying-and-managing-azure-landing-zone) into the same Microsoft Entra ID tenant in parallel with the current environment. This method provides a smooth and phased transition to the new landing zone architecture with minimal disruption to active workloads.

   This deployment creates a new management group structure. This structure aligns with Azure landing zone design principles and recommendations. It also ensures that these changes don't affect the existing environment.

   For information about minimizing disruption to applications and services during the migration, see [Adopt policy-driven guardrails](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/enterprise-scale/dine-guidance).

1. To duplicate the landing zone management group and its children (*corp* and *online* in the following diagram) including all policy assignments, configure them to *audit only* mode. On the policy assignments, set the [enforcementMode property](https://learn.microsoft.com/azure/governance/policy/concepts/assignment-structure#enforcement-mode) to `DoNotEnforce` or `Disabled`.

   This approach provides quick access to the new desired target architecture. Then the applications teams can assess the policies without the risk of affecting active applications.

    *[Image: Diagram that shows duplicate brownfield landing zones with audit only policies.]*

   > **Note:**
   > This approach has no additional cost because it only duplicates the management group hierarchy and the assigned policies, not the workloads.

1. (Optional) Work with application or service teams to migrate the workloads that are deployed in the original subscriptions into new Azure subscriptions. For more information, see [Transition existing Azure environments to the Azure landing zone reference architecture](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/enterprise-scale/transition#move-resources-in-azure). You can place workloads into the newly duplicated management group hierarchy under the correct management group, such as *corporate brownfield* or *online brownfield* in this example.

   For information about the effect on resources when migrating, see [Policies](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/enterprise-scale/transition#policies).

   Eventually, you can cancel the existing Azure subscription, and place it in the decommissioned management group.

   > **Note:**
   > You don't necessarily have to migrate the existing applications or services into new landing zones, or Azure subscriptions.

1. After the workload teams work with the platform teams to get their policy compliance into the required state, their subscriptions are moved to the proper management group, such as *corporate* or *online* in the following diagram. They're covered by the assigned policies and your team can efficiently and compliantly operate their workload.

   For more information, see [Readying your landing zone for migration guidance](https://learn.microsoft.com/azure/cloud-adoption-framework/migrate/azure-migration-guide/ready-alz).

The following diagram shows the state of this scenario during the migration.

*[Image: Diagram that shows a single subscription environment in the transition state.]*

> **Note:**
> The diagram above does not show the complete Azure landing zone reference architecture or all its Management Groups. This is intentional to focus on the transition being described. For the full architecture, see [What is an Azure landing zone?](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/).

## Summary

You used this approach to safely migrate your workloads in Azure by deploying the [Azure landing zone reference architecture](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/#azure-landing-zone-architecture) in parallel with your existing environment with minimal disruption.
