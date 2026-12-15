---
title: "Enforce cloud governance policies"
description: "Learn to enforce cloud governance policies in Azure environments. Use automated and manual approaches to ensure compliance and maintain cloud governance."
source_url: https://learn.microsoft.com/azure/cloud-adoption-framework/govern/enforce-cloud-governance-policies
source_commit: 2348ff3b394675f7b608efeb53f1eb741f2b9698
license: CC-BY-4.0
---

# Enforce cloud governance policies

Defining policies is not enough. The organization must enforce governance policies to ensure compliance. Cloud governance enforcement means implementing controls, processes, and tools so that cloud usage adheres to the governance policies. The cloud governance team sets the strategy and oversees enforcement, but enforcement is a shared responsibility. The cloud platform and workload teams handle day-to-day enforcement within their domains. It's generally recommended to automate enforcement wherever feasible, using cloud-native tools to enforce or check compliance. Use manual processes only where automation isn't possible.

*[Image: Diagram showing the process to set up and maintain cloud governance. The diagram shows five sequential steps: build a cloud governance team, assess cloud risks, document cloud governance policies, enforce cloud governance policies, and monitor cloud compliance. The first step you perform once. The last four steps you perform once to set up cloud governance and continuously to maintain cloud governance.]*

## 1. Define an approach for enforcing cloud governance policies

Start by creating an overarching strategy for how policies will be enforced across the organization. Key considerations include:

1. **Delegate governance responsibilities.** Empower individuals and teams to enforce governance within their scope of responsibility. For example, platform teams should apply policies that the workloads inherit and workload teams should enforce governance for their workload. The cloud governance team shouldn't be responsible for applying enforcement controls.

2. **Adopt an inheritance model.** Apply a hierarchical governance model where specific workloads inherit governance policies from the platform. This model helps ensure that organizational standards apply to the correct environments, such as purchasing requirements for cloud services. Follow the [design principles](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-principles) to establish a proper inheritance model.

3. **Discuss enforcement specifics.** Discuss where and how you apply governance policies. The goal is to find cost-effective ways to enforce compliance that accelerates productivity. Without a discussion, you risk blocking the progress of specific teams. It's important to find a balance that supports the business objectives while managing risk effectively.

4. **Use a monitor-first approach.** Don't block actions unless you understand them first. For lower-priority risk, start by monitoring compliance with cloud governance policies. After you understand the risk, you can move to more restrictive enforcement controls. A monitor-first approach gives you an opportunity to discuss the governance needs and realign the cloud governance policy and enforcement control to those needs.

5. **Prefer block lists.** Prefer block lists over allow lists. Block lists prevent the deployment of specific services. It's better to have a small list of services that you shouldn't use than a long list of services you can use. To avoid lengthy block lists, don't add new services to the block list by default.

6. **Define a tagging and naming strategy.** Establish systematic guidelines for naming and tagging cloud resources. It provides a structured framework for resource categorization, cost management, security, and compliance across the cloud environment. Allow teams, such as development teams, to add other tags for their unique needs.

## 2. Enforce cloud governance policies automatically

Use Azure's management and governance services to automate policy enforcement as much as possible. Automated enforcement improves consistency and reduces manual effort or error. Steps to implement automated governance:

1. **Start with a small set of automated policies.** Automate compliance on a small set of essential cloud governance policies. Implement and test automation to avoid operational disruptions. Expand your list of automated enforcement controls when ready.

2. **Use cloud governance tools.** Use the tools available in your cloud environment to enforce compliance. Azure's primary governance tool is [Azure Policy](https://learn.microsoft.com/azure/governance/policy/overview). Supplement Azure Policy with [Microsoft Defender for Cloud](https://learn.microsoft.com/azure/defender-for-cloud/defender-for-cloud-introduction) (security), [Microsoft Purview](https://learn.microsoft.com/purview/purview) (data), [Microsoft Entra ID Governance](https://learn.microsoft.com/entra/id-governance/identity-governance-overview) (identity), [Azure Monitor](https://learn.microsoft.com/azure/azure-monitor/fundamentals/overview) (operations), [management groups](https://learn.microsoft.com/azure/governance/management-groups/overview) (resource management), [infrastructure as code (IaC)](https://learn.microsoft.com/devops/deliver/what-is-infrastructure-as-code) (resource management), and configurations within each Azure service.

3. **Apply governance policies at the right scope.** Use an inheritance system where policies are set at a higher level, such as management groups. Policies at higher levels automatically apply to lower levels, such as subscriptions and resource groups. Policies apply even when there are changes within the cloud environment, lowering management overhead.

4. **Use policy enforcement points.** Set up policy enforcement points within your cloud environments that automatically apply governance rules. Consider predeployment checks, runtime monitoring, and automated remediation actions.

5. **Use policy as code.** Use IaC tools to [enforce governance policies through code](https://learn.microsoft.com/azure/governance/policy/concepts/policy-as-code). Policy as code enhances the automation of governance controls and ensures consistency across different environments. Consider using [Enterprise Azure Policy as Code](https://azure.github.io/enterprise-azure-policy-as-code/) (EPAC) to manage policies aligned with recommended Azure landing zone policies.

6. **Develop custom solutions as needed.** For custom governance actions, consider developing custom scripts or applications. Use Azure service APIs to gather data or manage resources directly.

### Azure facilitation: Enforcing cloud governance policies automatically

The following guidance can help you find the right tools to automate compliance with cloud governance policies in Azure. It provides a sample starting point for major categories of cloud governance.

#### Automate regulatory compliance governance

- **Apply regulatory compliance policies.** Use [built-in regulatory compliance policies](https://learn.microsoft.com/azure/governance/policy/samples/#regulatory-compliance) that align with compliance standards, such as HITRUST/HIPAA, ISO 27001, CMMC, FedRAMP, and PCI DSSv4.

- **Automate custom restrictions.** [Create custom policies](https://learn.microsoft.com/azure/governance/policy/tutorials/create-custom-policy-definition) to define your own rules for working with Azure.

#### Automate security governance

- **Apply security policies.** Use the [built-in security policies](https://learn.microsoft.com/azure/governance/policy/samples/) and [automated security compliance](https://learn.microsoft.com/azure/defender-for-cloud/security-policy-concept) to align with common security standards. There are built-in policies for NIST SP 800 series, Center for Internet Security benchmarks, and the Microsoft cloud security benchmark. Use built-in policies to [automate the security configuration](https://learn.microsoft.com/azure/governance/policy/samples/built-in-policies) of specific Azure services. [Create custom policies](https://learn.microsoft.com/azure/governance/policy/tutorials/create-custom-policy-definition) to define your own rules for working with Azure.

- **Apply identity governance.** Enable [Microsoft Entra multifactor authentication (MFA)](https://learn.microsoft.com/entra/identity/authentication/concept-mfa-howitworks) and [self-service password reset](https://learn.microsoft.com/entra/identity/authentication/concept-sspr-howitworks). [Eliminate weak passwords](https://learn.microsoft.com/entra/identity/authentication/concept-password-ban-bad-combined-policy). Automate other aspects of [identity governance](https://learn.microsoft.com/entra/id-governance/identity-governance-overview), such as access request workflows, access reviews, and identity lifecycle management. [Enable just-in-time access](https://learn.microsoft.com/entra/id-governance/privileged-identity-management/pim-configure) to limit access to important resources. Use [Conditional Access](https://learn.microsoft.com/entra/identity/conditional-access/concept-conditional-access-policy-common) policies to [grant or block](https://learn.microsoft.com/entra/identity/conditional-access/concept-conditional-access-grant) user and [device identities](https://learn.microsoft.com/entra/identity/devices/overview) access to cloud services.

- **Apply access controls.** Use [Azure role-based access control](https://learn.microsoft.com/azure/role-based-access-control/overview) (RBAC) and [attribute-based access control](https://learn.microsoft.com/azure/role-based-access-control/conditions-overview) (ABAC) to govern access to specific resources. Grant and deny permissions to users and groups. Apply the permission at the appropriate [scope](https://learn.microsoft.com/azure/role-based-access-control/scope-overview) (management group, subscription, resource group, or resource) to provide only the permission needed and limit management overhead.

#### Automate cost governance

- **Automate deployment restrictions.** [Disallow certain cloud resources](https://learn.microsoft.com/azure/governance/policy/tutorials/disallowed-resources) to prevent the use of cost-intensive resources.

- **Automate custom restrictions.** [Create custom policies](https://learn.microsoft.com/azure/governance/policy/tutorials/create-custom-policy-definition) to define your own rules for working with Azure.

- **Automate cost allocation.** Enforce tagging requirements to [group and allocate costs](https://learn.microsoft.com/azure/cost-management-billing/costs/enable-tag-inheritance) across environments (development, test, production), departments, or projects. Use tags to identify and track resources that are part of a cost optimization effort.

#### Automate operations governance

- **Automate redundancy.** Use built-in Azure policies to require a specified level of infrastructure redundancy, such as zone-redundant and geo-redundant instances.

- **Apply backup policies.** Use [backup policies](https://learn.microsoft.com/azure/backup/backup-center-govern-environment) to govern the backup frequency, retention period, and storage location. Align backup policies with data governance, regulatory compliance requirements, recovery time objective (RTO), and recovery point objective (RPO). Use the backup settings in individual Azure services, such as [Azure SQL Database](https://learn.microsoft.com/azure/azure-sql/database/automated-backups-overview), to configure the settings you need.

- **Meet the target service-level objective.** Restrict the deployment of certain services and service tiers (SKUs) that don't meet your target service-level objective. For example, use the `Not allowed resource types` policy definition in Azure Policy.

#### Automate data governance

- **Automate data governance.** Automate [data governance](https://learn.microsoft.com/purview/data-governance-overview) tasks, such as cataloging, mapping, securely sharing, and applying policies.

- **Automate data lifecycle management.** Implement storage policies and [lifecycle management for storage](https://learn.microsoft.com/azure/storage/blobs/lifecycle-management-policy-configure?tabs=azure-portal) to ensure data is stored efficiently and compliantly.

- **Automate data security.** Review and enforce [data protection strategies](https://learn.microsoft.com/azure/security/fundamentals/protection-customer-data), such as data segregation, encryption, and redundancy.

#### Automate resource management governance

- **Create a resource management hierarchy.** Use [management groups](https://learn.microsoft.com/azure/governance/management-groups/overview) to organize your subscriptions so that you can efficiently govern policies, access, and spending. Follow Azure landing zone [resource organization](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/design-area/resource-org) best practices.

- **Enforce a tagging strategy.** Ensure all Azure resources are consistently tagged to improve manageability, cost tracking, and compliance. [Define your tagging strategy](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/azure-best-practices/resource-tagging) and [manage tag governance](https://learn.microsoft.com/azure/governance/policy/tutorials/govern-tags).

- **Restrict which resources you can deploy.** [Disallow resource types](https://learn.microsoft.com/azure/governance/policy/tutorials/disallowed-resources) to restrict deployments of services that add unnecessary risk.

- **Restrict deployments to specific regions.** Control where resources are deployed to comply with regulatory requirements, manage costs, and reduce latency. For example, use the `Allowed locations` policy definition in Azure Policy. Also [enforce regional restrictions](https://learn.microsoft.com/azure/governance/policy/tutorials/policy-devops-pipelines) in your deployment pipeline.

- **Use infrastructure as code (IaC).** Automate infrastructure deployments using [Bicep, Terraform, or Azure Resource Manager templates (ARM templates)](https://learn.microsoft.com/azure/templates/). Store your IaC configurations in a source control system (GitHub or Azure Repos) to track changes and collaborate. Use [Azure landing zone reference architectures](https://learn.microsoft.com/azure/cloud-adoption-framework/ready/landing-zone/#azure-landing-zone-accelerators) to govern the deployment of your platform and application resources and avoid configuration drift over time.

- **Govern hybrid and multicloud environments.** [Govern hybrid and multicloud resources](https://learn.microsoft.com/azure/azure-arc/overview). Maintain consistency in management and policy enforcement.

#### Automate AI governance

- **Use the retrieval-augmented generation (RAG) pattern.** RAG adds an information retrieval system to control the grounding data that a generative AI model uses to generate a response and constrain generative AI to your content. See [Retrieval augmented generation (RAG) and indexes](https://learn.microsoft.com/azure/foundry/concepts/retrieval-augmented-generation).

- **Use AI development tools.** Use AI tools, like [Microsoft Agent Framework](https://learn.microsoft.com/agent-framework/overview/agent-framework-overview), that facilitate and standardize AI orchestration when developing applications that use AI.

- **Govern output generation.** Help [prevent abuse and harmful content generation](https://learn.microsoft.com/azure/ai-foundry/responsible-ai/openai/data-privacy). Use [AI content filtering](https://learn.microsoft.com/azure/ai-foundry/foundry-models/concepts/content-filter) and [AI abuse monitoring](https://learn.microsoft.com/azure/ai-foundry/openai/concepts/abuse-monitoring).

- **Configure data loss prevention.** Configure [data loss prevention for Foundry Tools](https://learn.microsoft.com/azure/ai-services/cognitive-services-data-loss-prevention). Configure the list of outbound URLs that your AI services resources are allowed to access.

- **Use system messages.** Use [system messages](https://learn.microsoft.com/azure/ai-foundry/openai/concepts/system-message) to guide the behavior of an AI system and tailor the outputs.

- **Apply the AI security baseline.** Use the [Azure AI security baseline](https://learn.microsoft.com/security/benchmark/azure/baselines/cognitive-services-security-baseline) to govern the security of AI systems.

## 3. Enforce cloud governance policies manually

Not everything can be automated perfectly. Sometimes a tool limitation or cost makes automated enforcement impractical. There will be cases, especially initially or for very custom processes, where manual governance is necessary. Also, smaller organizations might start with manual governance before automating. Key manual enforcement practices include:

1. **Use checklists.** Use governance checklists to make it easy for your teams to follow the cloud governance policies. For more information, see the [example compliance checklists](#example-cloud-governance-compliance-checklists).

2. **Provide regular training.** Conduct frequent training sessions for all relevant team members to ensure they're aware of the governance policies.

3. **Schedule regular reviews.** Implement a schedule for regular reviews and audits of cloud resources and processes to ensure compliance with governance policies. These reviews are critical for identifying deviations from established policies and taking corrective actions.

4. **Monitor manually.** Assign dedicated personnel to monitor the cloud environment for compliance with governance policies. Consider tracking the use of resources, managing access controls, and ensuring data protection measures are in place to align with the policies. For example, define a [comprehensive cost management approach](https://learn.microsoft.com/cloud-computing/finops/) to govern cloud costs.

## 4. Review policy enforcement

Regularly review and update compliance enforcement mechanisms. The goal is to keep cloud governance policy enforcement aligned with current needs, including developer, architect, workload, platform, and business requirements. To review policy enforcement, follow these recommendations:

1. **Engage with stakeholders.** Discuss the effectiveness of enforcement mechanisms with stakeholders. Ensure cloud governance enforcement aligns with business objectives and compliance requirements.

2. **Monitor requirements.** Update or remove enforcement mechanisms to align with new or updated requirements. Track changes in regulations and standards that require updates to your enforcement mechanisms. For example, Azure landing zone recommended policies can change over time. You should [detect](https://github.com/Azure/Enterprise-Scale/wiki/Migrate-ALZ-Policies-to-Built%E2%80%90in#detect-updates-to-policy) those policy changes, [update](https://github.com/Azure/Enterprise-Scale/wiki/update-alz-custom-policies-to-latest) to the latest Azure landing zone custom policies, or [migrate](https://github.com/Azure/Enterprise-Scale/wiki/Migrate-ALZ-Policies-to-Built%E2%80%90in) to built-in policies as needed.

## Example cloud governance compliance checklists

Compliance checklists help teams understand the governance policies that apply to them. The example compliance checklists use the policy statement from the [example cloud governance policies](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#document-cloud-governance-policies) and contain the cloud governance policy ID for cross-referencing.

| Category | Compliance requirement |
|----------|----------------|
| Regulatory compliance | &#9744; Microsoft Purview must be used to monitor sensitive data [(RC01)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). &#9744; Daily sensitive data compliance reports must be generated from Microsoft Purview [(RC02)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). |
| Security | &#9744; MFA must be enabled for all users [(SC01)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). &#9744; Access reviews must be conducted monthly in ID Governance [(SC02)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies). &#9744; Use the specified GitHub organization to host all application and infrastructure code [(SC03)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). &#9744; Teams that use libraries from public sources must adopt the quarantine pattern [(SC04)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). |
| Operations | &#9744; Production workloads should have an active-passive architecture across regions [(OP01)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). &#9744; All mission-critical workloads must implement a cross-region active-active architecture [(OP02)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). |
| Cost | &#9744; Workload teams must set budget alerts at the resource group level [(CM01)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). &#9744; Azure Advisor cost recommendations must be reviewed [(CM02)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). |
| Data | &#9744; Encryption in transit and at rest must be applied to all sensitive data [(DG01)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies). &#9744; Data lifecycle policies must be enabled for all sensitive data [(DG02)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). |
| Resource management | &#9744; Bicep must be used to deploy resources [(RM01)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). &#9744; Tags must be enforced on all cloud resources using Azure Policy [(RM02)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). |
| AI | &#9744; The AI content filtering configuration must be set to medium or higher [(AI01)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). &#9744; Customer-facing AI systems must be red-teamed monthly [(AI02)](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/document-cloud-governance-policies#example-cloud-governance-policies). |

## Next step

> [Monitor cloud governance](https://learn.microsoft.com/azure/cloud-adoption-framework/govern/monitor-cloud-governance)
