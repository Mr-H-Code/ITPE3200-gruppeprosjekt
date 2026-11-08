import { createRoot } from 'react-dom/client';
import App from './App.jsx';
import './styles.css';

// Give React control of the otherwise empty element in index.html.
createRoot(document.getElementById('root')).render(<App />);
