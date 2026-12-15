---
title: "Management recommendations for AI on Azure infrastructure"
description: "Learn how to manage AI on Azure infrastructure."
source_url: https://learn.microsoft.com/azure/cloud-adoption-framework/ai/infrastructure/management
source_commit: 2348ff3b394675f7b608efeb53f1eb741f2b9698
license: CC-BY-4.0
---

# Management for AI on Azure infrastructure

This article provides management recommendations for organizations running AI workloads on Azure infrastructure. Effective management of AI workloads on Azure requires continuous monitoring, optimization practices, and a strong backup and recovery strategy. These efforts minimize downtime and ensure reliability in AI operations.

## Monitor AI infrastructure

Monitoring AI infrastructure involves tracking and evaluating the performance, health, and availability of all components in an AI deployment on Azure infrastructure. Proactive monitoring allows organizations to detect and resolve potential issues before they affect operations.

- *Ensure monitoring by default.* Deploy the required Azure Monitor Agents for virtual machines and Azure Virtual Machine Scale Sets, including Azure Arc connected servers. Connect them to the central Log Analytics workspace in the management subscription.

- *Use Azure Update Manager.* You can monitor Windows and Linux update compliance across your machines in Azure and on-premises/on other cloud platforms (connected by [Azure Arc](https://learn.microsoft.com/azure/azure-arc/)) from a single pane of management. You can also use Update Manager to make real-time updates or schedule them within a defined maintenance window.

- *Monitor virtual machines.* [Monitor](https://learn.microsoft.com/azure/virtual-machines/monitor-vm) virtual machine (VM) host data (physical host) and VM guest data (operating system and application). Consider using [VM Insights](https://learn.microsoft.com/azure/azure-monitor/vm/vminsights-enable-overview) to simplify the onboarding, access predefined performance charts, and utilize dependency mapping. Track Spot VM evictions and maintenance events to manage interruptions effectively. [Learn more about scheduled events](https://learn.microsoft.com/azure/virtual-machines/linux/scheduled-events).

- *Monitor networks.* [Monitor and diagnose](https://learn.microsoft.com/azure/network-watcher/network-watcher-overview) networking issues without logging into your VMs. Get real-time performance information at the packet level. Troubleshoot performance issues with the [Performance Diagnostics tool](https://learn.microsoft.com/troubleshoot/azure/virtual-machines/windows/performance-diagnostics). [Track](https://learn.microsoft.com/azure/network-watcher/network-insights-overview) topology, health, and metrics for all deployed network resources.

- *Monitor storage.* Monitor the performance of storage, such as local SSDs, [attached disks](https://learn.microsoft.com/azure/virtual-machines/disks-metrics), file shares, and [Azure storage accounts](https://learn.microsoft.com/azure/azure-monitor/insights/storage-insights-overview).

- *Use orchestrator monitoring capabilities (if applicable).* Consider using the built-in monitoring capabilities of orchestrators like Azure CycleCloud, Azure Batch, and Azure Kubernetes Service (AKS). Follow the guidance for the orchestrator you choose:

    - *Azure CycleCloud or Azure CycleCloud Workspace for Slurm:* Track CPU, disk, and network metrics. Store data from Azure CycleCloud clusters to Log Analytics and create custom metrics dashboards. For more information, see [Monitoring Azure CycleCloud](https://learn.microsoft.com/azure/cyclecloud/concepts/monitoring). [Node Health Checks](https://github.com/Azure/azurehpc-health-checks#Configuration) are a set of automated tests to ensure that your HPC/AI hardware is healthy. You can run this check in Azure CycleCloud as part of cluster deployment or separately using the GitHub repo instructions. Ensure that you pay attention to the compatibility matrix in the documentation. Run where appropriate to ensure that you identify any unhealthy nodes before running your AI workloads.

    - *Azure Batch:* Collect job and task metrics such as active tasks, task duration, job start time, duration, task start time. Also collect pool metrics, such as idle nodes, running nodes, CPU usage, Disk I/O. For more information, see [Azure Batch monitoring](https://learn.microsoft.com/azure/batch/monitor-batch).

    - [*Azure Kubernetes Service*](https://learn.microsoft.com/azure/architecture/reference-architectures/containers/aks-gpu/gpu-aks). Use Azure Monitor for containers. Monitor pod performance, node health, and resource utilization. Set up alerts and custom dashboards.

## Manage business continuity and disaster recovery

Managing business continuity and disaster recovery for AI applications on Azure ensures that organizations can recover quickly from disruptions. By implementing strategies such as real-time replication, automated recovery, and regular backups, organizations safeguard their AI infrastructure against data loss and operational downtime.

- *Use Azure Site Recovery.* Site Recovery uses real-time replication and recovery automation to replicate workloads across regions. Built-in platform capabilities for VM workloads meet low RPO and RTO requirements. You can use Site Recovery to run recovery drills without affecting production workloads. You can also use Azure Policy to enable replication and to audit VM protection.

- *Use orchestrator capabilities (if applicable)*. Use your orchestrator to recover failed compute nodes. For example, configure Azure Batch to automatically [retry tasks](https://learn.microsoft.com/azure/batch/best-practices#pool-allocation-failures) if there's a failure.

- *Schedule backups.* Determine if you need to back up incremental changes to datasets and models daily or weekly. Backups could also include databases or entire datasets.

- *Ensure data compliance.* Make sure your backup strategy complies with data protection regulations. Comply with data residency requirements and store backups in appropriate geographic locations.

- *Create snapshots.* You can use the capabilities of your scheduler to take snapshots. For example, [CycleCloud](https://learn.microsoft.com/azure/cyclecloud/how-to/backup-and-restore) can take point-in-time snapshots of the underlying application datastore as recovery points.

## Next step

> [AI Security on Azure infrastructure](https://learn.microsoft.com/azure/cloud-adoption-framework/scenarios/ai/infrastructure/security)
