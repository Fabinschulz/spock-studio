use serde_json::Value;
use tauri::{AppHandle, State};

use crate::engine::Engine;
use crate::protocol::{method, validate_frontend_request, HostError};
use crate::status::{compose_status, Status};

#[tauri::command]
pub async fn engine_request(
    app: AppHandle,
    engine: State<'_, Engine>,
    envelope: Value,
) -> Result<Value, HostError> {
    let (method, params) = validate_frontend_request(&envelope)?;
    let result = engine.request(&method, params).await?;
    // A UI grava no motor; o host espelha para os avisos do sistema não usarem preferência velha.
    if method == "settings.notifications.set" {
        crate::approval_notice::apply_prefs(&app, &result);
    }
    Ok(result)
}

#[tauri::command]
pub async fn engine_status(engine: State<'_, Engine>) -> Result<Value, HostError> {
    let lifecycle = engine.status();
    if lifecycle != Status::Ready {
        return Ok(compose_status(lifecycle, None));
    }
    let health = engine
        .request(method::RUNTIME_HEALTH, serde_json::json!({}))
        .await
        .ok();
    Ok(compose_status(lifecycle, health.as_ref()))
}

#[tauri::command]
pub fn restart_engine(app: AppHandle, engine: State<'_, Engine>) -> Result<(), HostError> {
    engine.restart(app)
}
