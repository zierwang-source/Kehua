import { createRoot } from 'react-dom/client'
import { HashRouter } from 'react-router-dom'
import MeetingPage from './pages/MeetingPage'
import './style.css'
createRoot(document.getElementById('app')!).render(
  <HashRouter>
    <MeetingPage />
  </HashRouter>,
)

import './desk.css'
