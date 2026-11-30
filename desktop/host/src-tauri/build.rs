fn main() {
    // Só estes comandos existem para o frontend; cada um exige a permissão `allow-<nome>`
    // declarada em capabilities/default.json.
    let manifest = tauri_build::AppManifest::new().commands(&[
        "engine_request",
        "pick_project_folder",
        "engine_status",
        "restart_engine",
        "list_recent_projects",
        "open_recent_project",
        "open_external_link",
        "diagnostic_log",
        "third_party_notices",
        "terminal_open",
        "terminal_write",
        "terminal_resize",
        "terminal_close",
    ]);

    tauri_build::try_build(tauri_build::Attributes::new().app_manifest(manifest))
        .expect("falha ao gerar o manifesto de permissões do aplicativo");
}
