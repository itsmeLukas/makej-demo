import { Link } from 'react-router'

export function NotFoundPage() {
  return (
    <>
      <h1>Stránka nenalezena</h1>
      <p>
        Tahle adresa v Makej neexistuje. <Link to="/">Zpět na zakázky</Link>
      </p>
    </>
  )
}
