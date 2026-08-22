output "function_app_ids" {
  value = merge(
    { for k, m in module.publish : "publish-${k}" => m.function_app_id },
    { for k, m in module.preprocessing : "preprocessing-${k}" => m.function_app_id },
    { for k, m in module.subscription : "subscription-${k}" => m.function_app_id },
    { for k, m in module.decompress : "decompress-${k}" => m.function_app_id },
    { for k, m in module.transformation : "transformation-${k}" => m.function_app_id },
    { for k, m in module.compress : "compress-${k}" => m.function_app_id },
    { for k, m in module.postprocessing : "postprocessing-${k}" => m.function_app_id },
    { for k, m in module.delivery : "delivery-${k}" => m.function_app_id },
    { for k, m in module.sender : "sender-${k}" => m.function_app_id },
    { for k, m in module.sequence : "sequence-${k}" => m.function_app_id },
    { for k, m in module.apidelivery : "apidelivery-${k}" => m.function_app_id },
    { for k, m in module.webhookdelivery : "webhookdelivery-${k}" => m.function_app_id },
    { for k, m in module.facade : "facade-${k}" => m.function_app_id },
  )
}

output "principal_ids" {
  value = merge(
    { for k, m in module.publish : "publish-${k}" => m.principal_id },
    { for k, m in module.preprocessing : "preprocessing-${k}" => m.principal_id },
    { for k, m in module.subscription : "subscription-${k}" => m.principal_id },
    { for k, m in module.decompress : "decompress-${k}" => m.principal_id },
    { for k, m in module.transformation : "transformation-${k}" => m.principal_id },
    { for k, m in module.compress : "compress-${k}" => m.principal_id },
    { for k, m in module.postprocessing : "postprocessing-${k}" => m.principal_id },
    { for k, m in module.delivery : "delivery-${k}" => m.principal_id },
    { for k, m in module.sender : "sender-${k}" => m.principal_id },
    { for k, m in module.sequence : "sequence-${k}" => m.principal_id },
    { for k, m in module.apidelivery : "apidelivery-${k}" => m.principal_id },
    { for k, m in module.webhookdelivery : "webhookdelivery-${k}" => m.principal_id },
    { for k, m in module.facade : "facade-${k}" => m.principal_id },
  )
}
