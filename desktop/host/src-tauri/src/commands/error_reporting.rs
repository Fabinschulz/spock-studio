use tauri::State;

use crate::error_reporting::ErrorReporting;

/// A interface diz a escolha da pessoa na abertura e a cada mudança. Devolve se o envio do host ficou ligado: sem
/// destino neste build, ou sem como guardar a escolha, ele fica desligado. Assíncrono porque desligar espera a fila do
/// SDK esvaziar.
#[tauri::command(async)]
pub fn set_error_reporting(enabled: bool, reporting: State<'_, ErrorReporting>) -> bool {
    reporting.set_enabled(enabled)
}
