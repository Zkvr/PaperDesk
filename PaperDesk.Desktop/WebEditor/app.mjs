import { Editor, Extension } from '@tiptap/core'
import { EditorState, NodeSelection, Plugin } from '@tiptap/pm/state'
import { closeHistory } from '@tiptap/pm/history'
import { acceptsAttachments, attachmentDelta, attachmentIds, sameText } from './attachments.mjs'
import { createDocumentCodec } from './document.mjs'

const bridge = window.chrome?.webview
const codec = createDocumentCodec(crypto.randomUUID())
const menu = document.querySelector('#menu')
const sizeWarning = document.querySelector('#size-warning')
let scope, loading = false, allowedImages = new Map(), readOnly = true, sentBody
const send = (type, data = {}) => bridge?.postMessage({ type, revision: scope?.revision, ...data })
const label = (ru, en) => scope?.russian ? ru : en

function removePicture(id) {
  if (readOnly || !scope) return false
  let range
  editor.state.doc.forEach((node, at) => {
    if (node.type.name === 'image' && node.attrs.id === id) range = [at, at + node.nodeSize]
  })
  if (!range) return false
  editor.view.dispatch(closeHistory(editor.state.tr).delete(...range).scrollIntoView())
  editor.view.focus()
  return true
}

function insertionAnchor(at) {
  const { doc, selection } = editor.state
  const position = at == null ? selection.$from : doc.resolve(at)
  const content = doc.content.cut(0, position.depth ? position.before(1) : position.pos).toJSON()
  const prefix = codec.write({ type: 'doc', content }, scope.images).body
  return prefix ? prefix.split('\n').length + 1 : 0
}

const imageOwnership = Extension.create({
  name: 'paperdeskAttachments',
  addProseMirrorPlugins() {
    return [new Plugin({
      filterTransaction(transaction) {
        if (loading || !transaction.docChanged) return true
        return !readOnly && acceptsAttachments(transaction.doc, allowedImages, scope?.imageLimit ?? 8)
      },
    })]
  },
})

const editor = new Editor({
  element: document.querySelector('#editor'),
  extensions: [...codec.extensions, imageOwnership],
  content: { type: 'doc', content: [{ type: 'paragraph' }] },
  editable: false,
  editorProps: {
    attributes: { 'aria-label': 'Note editor', spellcheck: 'false' },
    handleClickOn(view, _pos, node, nodePos, event, direct) {
      if (!direct || node.type.name !== 'image' || event.button !== 0) return false
      if (event.detail > 1) { send('image', { id: node.attrs.id, action: 'open' }); return true }
      if (readOnly) return false
      view.dispatch(view.state.tr.setSelection(NodeSelection.create(view.state.doc, nodePos)))
      view.focus()
      return true
    },
    handleKeyDown(view, event) {
      if (readOnly || event.isComposing || event.altKey || event.ctrlKey || event.metaKey ||
        !['Backspace', 'Delete'].includes(event.key)) return false
      const { selection, doc } = view.state
      if (selection instanceof NodeSelection && selection.node.type.name === 'image')
        return removePicture(selection.node.attrs.id)
      // From a neighboring text block the first key selects the image; a second removes it.
      // Keep native joins for empty lines, table cells and list items.
      const here = selection.$from
      if (!selection.empty || here.depth !== 1 || !here.parent.content.size) return false
      const before = event.key === 'Backspace'
      if (here.parentOffset !== (before ? 0 : here.parent.content.size)) return false
      const at = before ? here.before(1) - 1 : here.after(1)
      if (at < 0 || doc.nodeAt(at)?.type.name !== 'image') return false
      view.dispatch(view.state.tr.setSelection(NodeSelection.create(doc, at)).scrollIntoView())
      return true
    },
    handlePaste(_view, event) {
      if (readOnly || !Array.from(event.clipboardData?.items ?? []).some(item => item.type.startsWith('image/'))) return false
      send('paste', { anchor: insertionAnchor() })
      return true
    },
    handleDrop(_view, event, _slice, moved) {
      if (readOnly || moved) return false
      const file = Array.from(event.dataTransfer?.files ?? []).find(item => item.type.startsWith('image/'))
      if (!file) return false
      if (file.size <= 20 * 1024 * 1024) {
        const reader = new FileReader()
        const revision = scope?.revision
        const anchor = insertionAnchor(_view.posAtCoords({ left: event.clientX, top: event.clientY })?.pos)
        reader.onload = () => {
          if (scope?.revision === revision && typeof reader.result === 'string')
            send('attach', { data: reader.result.split(',', 2)[1], anchor })
        }
        reader.readAsDataURL(file)
      }
      return true
    },
  },
  onFocus: () => send('focus', { editing: true }),
  onBlur: () => send('focus', { editing: false }),
  onUpdate({ editor: current, transaction }) {
    if (loading || !scope || readOnly) return
    const saved = codec.write(current.getJSON(), [...allowedImages.values()])
    // Never infer a deletion from a Markdown parser or serializer omission.
    const real = new Set(attachmentIds(current.state.doc))
    if (real.size !== saved.images.length || saved.images.some(item => !real.has(item.id))) {
      sizeWarning.textContent = label('Не удалось сохранить разметку изображений.', 'Could not save this image layout.')
      sizeWarning.hidden = false
      return
    }
    const delta = attachmentDelta(scope.images, saved.images)
    const picturesOnly = (delta.removed.length || delta.restored.length) && sameText(transaction.before, current.state.doc)
    const newline = scope.body.includes('\r\n') ? '\r\n' : '\n'
    const body = picturesOnly ? sentBody : saved.body.replace(/\n/g, newline)
    sizeWarning.hidden = true
    if (body === sentBody && JSON.stringify(saved.images) === JSON.stringify(scope.images)) return
    const change = { type: 'change', revision: scope.revision, images: saved.images, body, before: sentBody, ...delta }
    // Each UTF-16 code unit needs at most six JSON characters. Skip the extra pass for small edits.
    if ((body.length + sentBody.length) * 6 + 4096 > scope.maxChangeChars &&
        JSON.stringify(change).length > scope.maxChangeChars) {
      sizeWarning.textContent = label(
        'Правка не сохранена. Скопируйте текст перед закрытием или сократите его.',
        'Edit too large to save. Copy your text before closing or shorten it.')
      sizeWarning.hidden = false
      return
    }
    bridge?.postMessage(change)
    sentBody = body
    scope.images = saved.images
    for (const picture of saved.images) allowedImages.set(picture.id, picture)
  },
})

// A selection affordance outside the editable DOM cannot become part of a pasted note.
const removeButton = document.createElement('button')
removeButton.id = 'remove-picture'
removeButton.hidden = true
removeButton.type = 'button'
removeButton.textContent = '×'
document.body.append(removeButton)
let removeFrame
function moveRemoveButton() {
  cancelAnimationFrame(removeFrame)
  removeFrame = requestAnimationFrame(() => {
    const { selection } = editor.state
    const id = selection instanceof NodeSelection && selection.node.type.name === 'image' ? selection.node.attrs.id : null
    const img = !readOnly && id && editor.view.dom.querySelector('img[data-picture="' + CSS.escape(id) + '"]')
    const bounds = img && img.getBoundingClientRect()
    removeButton.hidden = !bounds || bounds.width < 48 || bounds.height < 50 || bounds.bottom < 45 ||
      bounds.top > innerHeight - 29 || !editor.isFocused && document.activeElement !== removeButton
    if (removeButton.hidden) return
    removeButton.dataset.id = id
    removeButton.title = label('Удалить изображение', 'Remove image')
    removeButton.setAttribute('aria-label', removeButton.title)
    removeButton.style.top = Math.max(3, bounds.top + 4) + 'px'
    removeButton.style.left = Math.max(0, Math.min(innerWidth, bounds.right) - 28) + 'px'
  })
}
removeButton.onmousedown = event => event.preventDefault()
removeButton.onclick = () => {
  const { selection } = editor.state
  if (selection instanceof NodeSelection && selection.node.attrs.id === removeButton.dataset.id)
    removePicture(removeButton.dataset.id)
}
editor.on('selectionUpdate', moveRemoveButton)
editor.on('focus', moveRemoveButton)
editor.on('blur', moveRemoveButton)
window.addEventListener('scroll', moveRemoveButton, { passive: true })
window.addEventListener('resize', moveRemoveButton)
editor.view.dom.addEventListener('load', moveRemoveButton, true)

function load(message) {
  const same = scope?.revision === message.revision
  const selection = same ? editor.state.selection.from : 0
  const alreadyCurrent = same && sentBody === message.body && JSON.stringify(scope.images) === JSON.stringify(message.images)
  if (!alreadyCurrent) sizeWarning.hidden = true
  scope = message
  sentBody = message.body
  readOnly = !message.editable
  document.documentElement.lang = message.russian ? 'ru' : 'en'
  document.body.style.fontSize = message.fontSize + 'px'
  document.body.style.fontFamily = message.font + ', "Segoe UI", sans-serif'
  editor.view.dom.setAttribute('aria-label', label('Текст заметки', 'Note editor'))
  editor.setEditable(!readOnly, false)
  moveRemoveButton()
  if (alreadyCurrent) return
  menu.hidden = true
  loading = true
  try {
    const json = codec.read(message.body, message.images)
    if (!json.content?.length) json.content = [{ type: 'paragraph' }]
    if (json.content.at(-1)?.type === 'image') json.content.push({ type: 'paragraph' })
    if (!same) allowedImages.clear()
    for (const picture of message.images) allowedImages.set(picture.id, picture)
    const ids = json.content.filter(node => node.type === 'image').map(node => node.attrs.id)
    if (ids.length !== message.images.length || message.images.some(item => !ids.includes(item.id)))
      throw new Error('Unresolved attachment')
    if (same) editor.chain().setMeta('addToHistory', false).setContent(json, { emitUpdate: false }).run()
    else {
      const { schema, plugins } = editor.state
      editor.view.updateState(EditorState.create({ schema, plugins, doc: schema.nodeFromJSON(json) }))
    }
    if (selection > 0) editor.commands.setTextSelection(Math.min(selection, editor.state.doc.content.size))
    if (!same) window.scrollTo(0, 0)
  } catch (error) {
    // A failed load must never leave the previous document editable under a new revision.
    readOnly = true
    scope = undefined
    allowedImages.clear()
    editor.setEditable(false, false)
    editor.commands.clearContent(false)
    sizeWarning.textContent = message.russian
      ? 'Не удалось открыть текст. Исходная заметка сохранена. Откройте её в простом редакторе.'
      : 'Could not open this text. The original note is unchanged. Open it in the plain editor.'
    sizeWarning.hidden = false
    console.error('Document load failed', error.name)
  } finally { loading = false }
}

function showMenu(entries, x = 8, y = 4) {
  menu.replaceChildren()
  for (const [caption, action] of entries) {
    const button = document.createElement('button')
    button.type = 'button'
    button.textContent = caption
    button.addEventListener('mousedown', event => event.preventDefault())
    button.addEventListener('click', () => { menu.hidden = true; action() })
    menu.append(button)
  }
  menu.hidden = false
  menu.style.left = Math.max(0, Math.min(x, innerWidth - menu.offsetWidth)) + 'px'
  menu.style.top = Math.max(0, Math.min(y, innerHeight - menu.offsetHeight)) + 'px'
}

const formatActions = {
  Bold: chain => chain.toggleBold(),
  Italic: chain => chain.toggleItalic(),
  Strike: chain => chain.toggleStrike(),
  Code: chain => chain.toggleCode(),
  Heading: chain => chain.toggleHeading({ level: 2 }),
  Bullet: chain => chain.toggleBulletList(),
  Number: chain => chain.toggleOrderedList(),
  Task: chain => chain.toggleTaskList(),
  Quote: chain => chain.toggleBlockquote(),
  Spoiler: chain => chain.setDetails(),
  Table: chain => chain.insertTable({ rows: 2, cols: 2, withHeaderRow: true }),
  AddRow: chain => chain.addRowAfter(),
  AddColumn: chain => chain.addColumnAfter(),
  RemoveRow: chain => chain.deleteRow(),
  RemoveColumn: chain => chain.deleteColumn(),
  RemoveTable: chain => chain.deleteTable(),
}

function requestFormat() {
  if (readOnly) return
  menu.hidden = true
  send('formatMenu', { inTable: editor.isActive('table') })
}

document.addEventListener('contextmenu', event => {
  const picture = event.target.closest?.('img[data-picture]')
  if (!picture) return
  event.preventDefault()
  const id = picture.dataset.picture
  const layout = scope?.images.find(item => item.id === id)
  if (!layout) return
  const entries = [
    [label('Открыть изображение', 'Open image'), () => send('image', { id, action: 'open' })],
    [label('Копировать изображение', 'Copy image'), () => send('image', { id, action: 'copy' })],
  ]
  if (!readOnly) {
    for (const [mode, caption] of [['inline', label('В тексте', 'In text')], ['overlay', label('Поверх текста', 'Over text')], ['wrap', label('Обтекание', 'Wrap text')]]) {
      entries.push([(mode === layout.mode ? '✓ ' : '') + caption, () => {
        let position
        editor.state.doc.descendants((node, at) => { if (node.type.name === 'image' && node.attrs.id === id) position = at })
        if (position !== undefined)
          editor.chain().focus().setNodeSelection(position).updateAttributes('image', { mode }).run()
      }])
    }
    entries.push([label('Удалить изображение', 'Remove image'), () => removePicture(id)])
  }
  showMenu(entries, event.clientX, event.clientY)
})
document.addEventListener('pointerdown', event => { if (!menu.contains(event.target)) menu.hidden = true })
document.addEventListener('keydown', event => {
  if (event.key === 'Escape' && !menu.hidden) { menu.hidden = true; event.preventDefault() }
  if (event.ctrlKey && event.shiftKey && event.code === 'KeyT' && !scope?.canSearch) { event.preventDefault(); send('trace') }
  if (event.ctrlKey && event.shiftKey && event.code === 'KeyF') { event.preventDefault(); requestFormat() }
  if (event.ctrlKey && !event.shiftKey && event.code === 'KeyN') { event.preventDefault(); send('newNote') }
  if (scope?.canSearch && event.ctrlKey && !event.shiftKey && !event.altKey && event.code === 'KeyF') {
    event.preventDefault(); send('search')
  }
  if (event.shiftKey && event.key === 'Tab' && !editor.isActive('table')) { event.preventDefault(); send('title') }
})

bridge?.addEventListener('message', ({ data }) => {
  if (data.type === 'load') load(data)
  else if (data.revision === scope?.revision) {
    // The host receives this reply after earlier change messages from this document.
    if (data.type === 'flush') send('flushed', { id: data.id, action: sizeWarning.hidden ? 'saved' : 'blocked' })
    if (data.type === 'format') requestFormat()
    if (data.type === 'formatAction' && !readOnly && Object.hasOwn(formatActions, data.action))
      formatActions[data.action](editor.chain().focus()).run()
    if (data.type === 'focus') editor.commands.focus()
    if (data.type === 'blur') { menu.hidden = true; editor.commands.blur() }
  }
})
send('ready')
