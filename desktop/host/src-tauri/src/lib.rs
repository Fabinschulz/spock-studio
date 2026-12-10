mod approval_notice;
mod atomic_file;
mod commands;
mod diagnostic_log;
mod engine;
mod error_reporting;
mod protocol;
mod recents;
mod redaction;
mod resources;
mod status;
mod terminal;
mod writer;

use std::path::PathBuf;
use std::sync::{Mutex, MutexGuard, PoisonError};

use tauri::{AppHandle, Manager, RunEvent};

use approval_notice::ApprovalNotice;
use diagnostic_log::Diagnostics;
use engine::Engine;
use error_reporting::ErrorReporting;
use recents::Recents;
use terminal::Terminals;

/// Um mutex envenenado (uma thread entrou em pânico com ele travado) não derruba o host: o estado protegido aqui é
/// simples e continua utilizável.
pub(crate) fn lock<T>(mutex: &Mutex<T>) -> MutexGuard<'_, T> {
    mutex.lock().unwrap_or_else(PoisonError::into_inner)
}

/// Um arquivo de estado na pasta de dados do aplicativo; sem ela, na pasta temporária, onde só vale enquanto durar.
fn data_file(app: &AppHandle, name: &str) -> PathBuf {
    app.path()
        .app_data_dir()
        .map(|dir| dir.join(name))
        .unwrap_or_else(|_| std::env::temp_dir().join(name))
}

pub fn run() {
    let diagnostics = Diagnostics::default();
    tauri::Builder::default()
        .plugin(tauri_plugin_single_instance::init(|app, _args, _cwd| {
            if let Some(window) = app.get_webview_window("main") {
                let _ = window.unminimize();
                let _ = window.set_focus();
            }
        }))
        .plugin(tauri_plugin_dialog::init())
        .plugin(tauri_plugin_notification::init())
        .plugin(tauri_plugin_shell::init())
        .manage(Engine::new(diagnostics.clone()))
        .manage(diagnostics.clone())
        .manage(Terminals::default())
        .manage(ApprovalNotice::default())
        .setup(move |app| {
            app.manage(Recents::load(
                data_file(app.handle(), recents::FILE_NAME),
                diagnostics.clone(),
            ));

            let reporting = ErrorReporting::load(
                data_file(app.handle(), error_reporting::FILE_NAME),
                diagnostics,
            );
            reporting.install_panic_hook();
            app.manage(reporting);

            approval_notice::bring_window_forward_on_click(app.handle());

            let engine = app.state::<Engine>().inner().clone();
            engine.boot(app.handle().clone());
            Ok(())
        })
        .invoke_handler(tauri::generate_handler![
            commands::engine::engine_request,
            commands::engine::engine_status,
            commands::engine::restart_engine,
            commands::projects::pick_project_folder,
            commands::projects::list_recent_projects,
            commands::projects::open_recent_project,
            commands::projects::forget_recent_project,
            commands::projects::restore_recent_project,
            commands::links::open_external_link,
            commands::about::diagnostic_log,
            commands::error_reporting::set_error_reporting,
            commands::about::third_party_notices,
            commands::terminal::terminal_open,
            commands::terminal::terminal_write,
            commands::terminal::terminal_resize,
            commands::terminal::terminal_close
        ])
        .build(tauri::generate_context!())
        .expect("falha ao iniciar o aplicativo Spock Studio")
        .run(|app, event| {
            if let RunEvent::Exit = event {
                app.state::<Terminals>().close_all();
                app.state::<Engine>().shutdown();
                if let Some(reporting) = app.try_state::<ErrorReporting>() {
                    reporting.shutdown();
                }
            }
        });
}
