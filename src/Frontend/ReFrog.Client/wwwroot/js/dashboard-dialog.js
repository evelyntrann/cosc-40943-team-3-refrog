// Opens a location's insights on the event dashboard (#186) as a native modal <dialog>. The browser then keeps
// keyboard focus inside it, makes the page behind it inert, closes it on Escape, and returns focus to the button
// that opened it. Closing uses <form method="dialog"> in the markup, so it needs no script.
export function showModal(dialog) {
  if (dialog && !dialog.open) {
    dialog.showModal();
  }
}
